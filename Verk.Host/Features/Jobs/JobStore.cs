using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Jobs;

public sealed class JobStore(IDbContextFactory<VerkDbContext> databases)
{
    public IReadOnlyList<JobSummary> List()
    {
        using var database = databases.CreateDbContext();

        var latest = database.JobVersions.AsNoTracking()
            .GroupBy(version => version.JobId)
            .Select(versions => versions.OrderByDescending(version => version.Id).First())
            .ToList();

        var deployed = database.JobVersions.AsNoTracking()
            .Where(version => version.DeployedAt != null)
            .GroupBy(version => version.JobId)
            .Select(versions => versions.OrderByDescending(version => version.Id).First())
            .ToDictionary(version => version.JobId);

        return latest
            .Select(version => Summarize(version, deployed.GetValueOrDefault(version.JobId)))
            .OrderBy(job => job.Id, StringComparer.Ordinal)
            .ToList();
    }

    public JobSummary? Find(string jobId)
    {
        using var database = databases.CreateDbContext();
        var versions = database.JobVersions.AsNoTracking().Where(version => version.JobId == jobId);

        var latest = versions.OrderByDescending(version => version.Id).FirstOrDefault();
        var deployed = versions.Where(version => version.DeployedAt != null).OrderByDescending(version => version.Id).FirstOrDefault();

        return latest is null ? null : Summarize(latest, deployed);
    }

    public JobVersion? FindVersion(string? versionId)
    {
        using var database = databases.CreateDbContext();
        return database.JobVersions.AsNoTracking().FirstOrDefault(version => version.Id == versionId);
    }

    public bool Exists(string jobId)
    {
        using var database = databases.CreateDbContext();
        return database.JobVersions.Any(version => version.JobId == jobId);
    }

    internal JobVersion SavePrepared(string jobId, string prepared, Dictionary<string, string>? pages, string? expectedRevision = null) =>
        AddVersion(jobId, prepared, pages, requireNew: false, reuseLatest: true, expectedRevision)!;

    public JobVersion Upload(string jobId, string source, Dictionary<string, string>? pages = null) =>
        AddVersion(jobId, JobSource.Prepare(source), pages, requireNew: false)!;

    public bool TryCreateJob(string jobId, string source) =>
        AddVersion(jobId, JobSource.Prepare(source), null, requireNew: true) is not null;

    private JobVersion? AddVersion(string jobId, string prepared, Dictionary<string, string>? pages, bool requireNew,
        bool reuseLatest = false, string? expectedRevision = null)
    {
        var (pagesJson, widgetSource) = JobPages.Serialize(pages);
        var inputs = JobSource.Inspect(prepared);

        using var database = databases.CreateDbContext();
        using var transaction = database.Database.BeginTransaction();
        var latest = database.JobVersions.Where(version => version.JobId == jobId).OrderByDescending(version => version.Id).FirstOrDefault();
        if (expectedRevision is not null && latest?.Id != expectedRevision)
        {
            throw new ApiProblem(StatusCodes.Status409Conflict,
                "The source changed. Read the latest revision with get_job_source, merge your changes and test again.");
        }
        if (reuseLatest && latest is not null && latest.Source == prepared &&
            (latest.PagesJson, latest.WidgetSource) == (pagesJson, widgetSource))
        {
            return latest;
        }
        if (requireNew && latest is not null)
        {
            return null;
        }

        var number = latest switch
        {
            null => 1,
            { DeployedAt: null } draft => draft.Number,
            _ => latest.Number + 1,
        };

        var uploadedAt = DateTimeOffset.UtcNow;
        var version = new JobVersion
        {
            Id = NextVersionId(latest?.Id, uploadedAt),
            JobId = KeyName.Require(jobId),
            Number = number,
            Source = prepared,
            PagesJson = pagesJson,
            WidgetSource = widgetSource,
            Credentials = inputs.Credentials,
            Variables = inputs.Variables,
            Schedule = pagesJson is null ? JobSource.Schedule(prepared) : null,
            UploadedAt = uploadedAt,
        };

        database.JobVersions.Add(version);
        database.SaveChanges();
        transaction.Commit();
        return version;
    }

    private static string NextVersionId(string? previousId, DateTimeOffset uploadedAt)
    {
        var timestamp = uploadedAt.ToUnixTimeMilliseconds();
        if (previousId is not null)
        {
            // Version 7 UUIDs have a random suffix within each millisecond.
            timestamp = Math.Max(timestamp, Convert.ToInt64(previousId[..12], 16) + 1);
        }

        return Guid.CreateVersion7(DateTimeOffset.FromUnixTimeMilliseconds(timestamp)).ToString("N");
    }

    public bool Deploy(string jobId, string versionId)
    {
        using var database = databases.CreateDbContext();
        var latest = database.JobVersions.Where(v => v.JobId == jobId).OrderByDescending(v => v.Id).Select(v => v.Id).Take(1);
        return database.JobVersions
            .Where(v => v.Id == versionId && v.DeployedAt == null && latest.Contains(v.Id))
            .ExecuteUpdate(update => update.SetProperty(v => v.DeployedAt, DateTimeOffset.UtcNow)
                .SetProperty(v => v.AppEnabled, v => v.PagesJson != null)) == 1;
    }

    public void SetAppEnabled(string versionId, bool enabled)
    {
        using var database = databases.CreateDbContext();
        database.JobVersions.Where(v => v.Id == versionId).ExecuteUpdate(update => update.SetProperty(v => v.AppEnabled, enabled));
    }

    public void SaveDatabase(string jobId, byte[]? content)
    {
        if (content is null)
        {
            return;
        }

        using var database = databases.CreateDbContext();
        var app = new AppDatabase { JobId = jobId, Content = content };
        database.Entry(app).State = database.AppDatabases.Any(item => item.JobId == jobId) ? EntityState.Modified : EntityState.Added;
        database.SaveChanges();
    }

    public void Delete(string jobId)
    {
        using var database = databases.CreateDbContext();
        using var transaction = database.Database.BeginTransaction();
        database.JobVersions.Where(version => version.JobId == jobId).ExecuteDelete();
        database.JobStates.Where(state => state.JobId == jobId).ExecuteDelete();
        database.AppDatabases.Where(app => app.JobId == jobId).ExecuteDelete();
        database.DashboardPins.Where(pin => pin.JobId == jobId).ExecuteDelete();
        transaction.Commit();
    }

    public JobState? FindState(string jobId)
    {
        using var database = databases.CreateDbContext();
        return database.JobStates.AsNoTracking().FirstOrDefault(state => state.JobId == jobId);
    }

    public bool HasDatabase(string jobId)
    {
        using var database = databases.CreateDbContext();
        return database.AppDatabases.Any(app => app.JobId == jobId);
    }

    public byte[]? ReadDatabase(string jobId)
    {
        using var database = databases.CreateDbContext();
        return database.AppDatabases.Where(app => app.JobId == jobId).Select(app => app.Content).FirstOrDefault();
    }

    public bool TryClearState(string jobId)
    {
        using var database = databases.CreateDbContext();
        using var transaction = database.Database.BeginTransaction();
        if (database.Runs.Any(run => run.JobId == jobId && run.Status == Runs.RunStatus.Running &&
            (run.Trigger == Runs.RunTrigger.Schedule || run.Trigger == Runs.RunTrigger.Manual)))
        {
            return false;
        }
        database.JobStates.Where(state => state.JobId == jobId).ExecuteDelete();
        transaction.Commit();
        return true;
    }

    private static JobSummary Summarize(JobVersion latest, JobVersion? deployed) =>
        new(latest.JobId, deployed, latest.Id == deployed?.Id ? null : latest);
}
