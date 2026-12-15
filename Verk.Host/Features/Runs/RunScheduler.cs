using Verk.Host.Features.Jobs;

namespace Verk.Host.Features.Runs;

public sealed class RunScheduler(JobStore jobs, RunStore runs, RunLauncher launcher, JobSchedule schedule, ILogger<RunScheduler> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private readonly DateTimeOffset startedAt = DateTimeOffset.UtcNow;
    private readonly Dictionary<string, DateTimeOffset?> dueByVersion = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                Tick(DateTimeOffset.UtcNow);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Checking schedules failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal void Tick(DateTimeOffset now)
    {
        var scheduled = jobs.List()
            .Select(job => job.Deployed)
            .OfType<JobVersion>()
            .Where(version => !version.IsApp && version.Schedule is not null)
            .ToDictionary(version => version.Id);

        foreach (var stale in dueByVersion.Keys.Where(id => !scheduled.ContainsKey(id)).ToList())
        {
            dueByVersion.Remove(stale);
        }

        foreach (var version in scheduled.Values)
        {
            if (!dueByVersion.TryGetValue(version.Id, out var due))
            {
                var since = version.DeployedAt > startedAt ? version.DeployedAt.Value : startedAt;
                due = dueByVersion[version.Id] = schedule.Next(version.Schedule, since);
                if (due is null && !JobSchedule.IsValid(version.Schedule!))
                {
                    logger.LogWarning("Skipping invalid schedule for {JobId} v{Version}", version.JobId, version.Number);
                }
            }

            if (due is null || due > now)
            {
                continue;
            }

            dueByVersion[version.Id] = schedule.Next(version.Schedule, now);

            if (runs.HasUnfinished(version.JobId))
            {
                logger.LogWarning("Skipped the scheduled run of {JobId}: its previous run hasn't finished", version.JobId);
                continue;
            }

            var run = launcher.StartScheduled(version);
            logger.LogInformation("Scheduled run {RunId} of {JobId} v{Version}: {Status}", run.Id, version.JobId, version.Number, run.Status);
        }
    }
}
