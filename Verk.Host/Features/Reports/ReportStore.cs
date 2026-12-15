using Verk.Client;
using Verk.Host.Features.Runs;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Reports;

public sealed record ReportSummary(Run Run, string Title, Run? NewerRun);

public sealed record PublicationStatus(Run LastRun, ReportSummary? Report)
{
    public string? FirstSnapshotStatus => Report is not null ? null : LastRun.Status switch
    {
        RunStatus.Queued => "First snapshot queued",
        RunStatus.Running => "Creating first snapshot",
        RunStatus.Succeeded => "No snapshot published",
        _ => "First snapshot failed",
    };
}

public sealed record ReportEdition(Run Run, ReportDocument Document, bool HasResult, string? PreviousId, string? NextId);

public sealed class ReportStore(IDbContextFactory<VerkDbContext> databases)
{
    public IReadOnlySet<string> JobIds()
    {
        using var database = databases.CreateDbContext();
        return Published(database).Select(run => run.JobId).Distinct().ToHashSet();
    }

    public bool Exists(string jobId)
    {
        using var database = databases.CreateDbContext();
        return Published(database).Any(run => run.JobId == jobId);
    }

    public IReadOnlyList<ReportSummary> Latest(string? jobId = null, bool widgetsOnly = false) =>
        Statuses(jobId, widgetsOnly).Select(status => status.Report).OfType<ReportSummary>().ToList();

    public IReadOnlyDictionary<string, PublicationStatus> WidgetStatuses() =>
        Statuses(null, widgetsOnly: true).ToDictionary(status => status.LastRun.JobId);

    private IEnumerable<PublicationStatus> Statuses(string? jobId, bool widgetsOnly)
    {
        using var database = databases.CreateDbContext();
        var latest = from run in JobRuns(database, widgetsOnly)
                     where jobId == null || run.JobId == jobId
                     join report in database.RunReports on run.Id equals report.RunId into reports
                     from report in reports.DefaultIfEmpty()
                     group new { run.Id, Published = run.Status == RunStatus.Succeeded && report != null } by run.JobId
                     into job
                     select new
                     {
                         LastRunId = job.Max(item => item.Id),
                         PublishedId = job.Max(item => item.Published ? item.Id : null),
                     };

        var statuses = from pair in latest
                       join last in database.Runs on pair.LastRunId equals last.Id
                       join published in database.Runs on pair.PublishedId equals published.Id into publications
                       from run in publications.DefaultIfEmpty()
                       join document in database.RunReports on pair.PublishedId equals document.RunId into documents
                       from report in documents.DefaultIfEmpty()
                       orderby report.Title, last.JobId
                       select new { Last = last, Published = run, report.Title };

        foreach (var item in statuses.AsNoTracking())
        {
            yield return new PublicationStatus(item.Last, item.Published is null ? null :
                new ReportSummary(item.Published, item.Title, item.Last.Id == item.Published.Id ? null : item.Last));
        }
    }

    public ReportEdition? Edition(string jobId, string runId)
    {
        using var database = databases.CreateDbContext();
        var editions = Published(database).Where(run => run.JobId == jobId);
        var edition = (from run in editions
                       join report in database.RunReports on run.Id equals report.RunId
                       where run.Id == runId
                       select new
                       {
                           Run = run,
                           report.Json,
                           HasResult = database.RunOutputs.Any(o => o.RunId == run.Id && o.Result != null),
                       }).SingleOrDefault();
        if (edition is null)
        {
            return null;
        }

        var ids = editions.Select(run => run.Id);
        var previous = ids.Where(id => string.Compare(id, runId) < 0).OrderDescending().FirstOrDefault();
        var next = ids.Where(id => string.Compare(id, runId) > 0).Order().FirstOrDefault();
        return new ReportEdition(edition.Run, ReportDocument.Parse(edition.Json), edition.HasResult, previous, next);
    }

    public IReadOnlyDictionary<string, ReportDocument> Previews(string[] runIds)
    {
        using var database = databases.CreateDbContext();
        return database.RunReports.AsNoTracking().Where(report => runIds.Contains(report.RunId))
            .ToDictionary(report => report.RunId, report => ReportDocument.Parse(report.Json));
    }

    private static IQueryable<Run> Published(VerkDbContext database) =>
        JobRuns(database).Where(run => run.Status == RunStatus.Succeeded &&
            database.RunReports.Any(report => report.RunId == run.Id));

    // Past runs survive deletion. Only editions from this job's own deployments belong at its stable URL.
    private static IQueryable<Run> JobRuns(VerkDbContext database, bool widgetsOnly = false) =>
        from run in database.Runs.AsNoTracking()
        join version in database.JobVersions on run.VersionId equals version.Id
        where version.DeployedAt != null && version.PagesJson == null &&
            // Carry snapshots across widget updates, but start fresh after a job or app deployment.
            (!widgetsOnly || version.WidgetSource != null && !database.JobVersions.Any(later =>
                later.JobId == version.JobId && later.DeployedAt != null && later.WidgetSource == null &&
                string.Compare(later.Id, version.Id) > 0)) &&
            (run.Trigger == RunTrigger.Manual || run.Trigger == RunTrigger.Schedule)
        select run;
}
