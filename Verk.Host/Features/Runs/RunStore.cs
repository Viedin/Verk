using Verk.Client;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Reports;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Runs;

public sealed class RunStore(IDbContextFactory<VerkDbContext> databases)
{
    public Run Create(JobVersion version, RunTrigger trigger)
    {
        var run = Run.Queue(version, trigger);

        using var database = databases.CreateDbContext();
        database.Runs.Add(run);
        database.RunOutputs.Add(new RunOutput { RunId = run.Id });
        database.SaveChanges();

        return run;
    }

    public void Save(Run run)
    {
        using var database = databases.CreateDbContext();
        database.Runs.Update(run);
        database.SaveChanges();
    }

    public Run? Find(string runId)
    {
        using var database = databases.CreateDbContext();
        return database.Runs.AsNoTracking().FirstOrDefault(run => run.Id == runId);
    }

    public RunActivity Activity(DateTimeOffset now, string? range)
    {
        using var database = databases.CreateDbContext();
        var activity = new RunActivity(now, range);
        var periods = activity.Periods;
        var format = range == "24h" ? "%Y%m%d%H" : "%Y%m%d00";
        var totals = database.Database.SqlQuery<RunTotal>($"""
            SELECT strftime({format}, QueuedAt) AS Period, Status, "Trigger", count(*) AS Count
            FROM Runs WHERE QueuedAt >= {activity.Window.Start} AND QueuedAt < {activity.Window.End}
            GROUP BY Period, Status, "Trigger"
            """);
        var byKey = periods.ToDictionary(period => period.Key);
        foreach (var total in totals)
        {
            var status = Enum.Parse<RunStatus>(total.Status);
            byKey[total.Period].Add(status, total.Count);
            activity.Window.Add(status, total.Count);
            activity.Refresh |= status == RunStatus.Queued ||
                status == RunStatus.Running && total.Trigger != nameof(RunTrigger.App);
        }
        return activity;
    }

    private sealed record RunTotal(string Period, string Status, string Trigger, int Count);

    public IReadOnlyList<Run> List(int count, RunPeriod? period = null, bool issuesOnly = false)
    {
        using var database = databases.CreateDbContext();
        var query = period is null ? database.Runs : database.Runs.FromSql($"""
            SELECT * FROM Runs WHERE QueuedAt >= {period.Start} AND QueuedAt < {period.End}
            """);
        if (issuesOnly)
        {
            query = query.Where(run => run.Status != RunStatus.Succeeded && run.Status != RunStatus.Queued && run.Status != RunStatus.Running);
        }
        return query.AsNoTracking().OrderByDescending(run => run.Id).Take(count).ToList();
    }

    public IReadOnlyList<Run> ListForJob(string jobId, int count)
    {
        using var database = databases.CreateDbContext();
        return database.Runs.AsNoTracking().Where(run => run.JobId == jobId).OrderByDescending(run => run.Id).Take(count).ToList();
    }

    public bool PassedTest(string versionId)
    {
        using var database = databases.CreateDbContext();
        return database.Runs.Any(run => run.VersionId == versionId && run.Trigger == RunTrigger.Test && run.Status == RunStatus.Succeeded);
    }

    public bool HasUnfinished(string jobId)
    {
        using var database = databases.CreateDbContext();
        return database.Runs.Any(run => run.JobId == jobId && (run.Status == RunStatus.Queued || run.Status == RunStatus.Running));
    }

    public IReadOnlyDictionary<string, Run> LatestPerJob()
    {
        using var database = databases.CreateDbContext();
        return database.Runs.AsNoTracking()
            .GroupBy(run => run.JobId)
            .Select(runs => runs.OrderByDescending(run => run.Id).First())
            .ToDictionary(run => run.JobId);
    }

    public string? ReadLogs(string runId)
    {
        using var database = databases.CreateDbContext();
        var logs = database.RunOutputs.Where(output => output.RunId == runId).Select(output => output.Logs).FirstOrDefault();
        return string.IsNullOrEmpty(logs) ? null : logs;
    }

    public string? ReadResult(string runId)
    {
        using var database = databases.CreateDbContext();
        return database.RunOutputs.Where(output => output.RunId == runId).Select(output => output.Result).FirstOrDefault();
    }

    public string? ReadReport(string runId)
    {
        using var database = databases.CreateDbContext();
        return database.RunReports.Where(report => report.RunId == runId).Select(report => report.Json).FirstOrDefault();
    }

    public void SaveLogs(string runId, string logs)
    {
        using var database = databases.CreateDbContext();
        database.RunOutputs.Where(output => output.RunId == runId).ExecuteUpdate(output => output.SetProperty(o => o.Logs, logs));
    }

    public string? ReadState(string runId)
    {
        using var database = databases.CreateDbContext();
        return database.RunOutputs.Where(output => output.RunId == runId).Select(output => output.State).FirstOrDefault();
    }

    public IReadOnlyList<Run> PendingCleanup()
    {
        using var database = databases.CreateDbContext();
        return database.Runs.AsNoTracking()
            .Where(run => run.Status == RunStatus.Running || run.Status == RunStatus.SaveFailed || run.Status == RunStatus.CleanupFailed ||
                run.Trigger == RunTrigger.App && run.Status == RunStatus.Queued)
            .ToList();
    }

    public void SaveCompleted(Run run, string? result, string? state, string? report = null, bool requireWidget = false)
    {
        using var database = databases.CreateDbContext();
        var document = report is null ? null : ReportDocument.Parse(report);
        if (requireWidget && run.Status == RunStatus.Succeeded && document?.Widget is null)
        {
            throw new InvalidDataException("Publish a widget in Run.cs with await job.Widget(title, await Widget.RenderAsync(model)).PublishAsync().");
        }

        if (report is not null && document is not null)
        {
            database.RunReports.Add(new RunReport(run.Id, document.Title, report));
        }

        using var transaction = database.Database.BeginTransaction();
        database.RunOutputs
            .Where(output => output.RunId == run.Id)
            .ExecuteUpdate(output => output.SetProperty(o => o.Result, result).SetProperty(o => o.State, state));
        database.Runs.Update(run);

        if (state is not null && run.Status == RunStatus.Succeeded && !run.IsTest && database.JobVersions.Any(version => version.Id == run.VersionId))
        {
            var saved = new JobState { JobId = run.JobId, Value = state, RunId = run.Id, SavedAt = DateTimeOffset.UtcNow };
            database.Entry(saved).State = database.JobStates.Any(item => item.JobId == run.JobId) ? EntityState.Modified : EntityState.Added;
        }

        database.SaveChanges();
        transaction.Commit();
    }

    public void InterruptUnfinished()
    {
        using var database = databases.CreateDbContext();
        database.Runs
            .Where(run => run.Status == RunStatus.Queued || run.Status == RunStatus.Running)
            .ExecuteUpdate(run => run
                .SetProperty(r => r.Status, RunStatus.Interrupted)
                .SetProperty(r => r.FinishedAt, DateTimeOffset.UtcNow)
                .SetProperty(r => r.Error, "The host stopped before the run finished."));
    }
}
