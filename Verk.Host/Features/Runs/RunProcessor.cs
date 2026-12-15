using Verk.Host.Features.Apps;
using Microsoft.Extensions.Options;

namespace Verk.Host.Features.Runs;

public sealed class RunProcessor(RunStore runs, RunQueue queue, RunExecutor executor, IWorkerRuntime workers, AppManager apps, IOptions<VerkOptions> options) : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var run in runs.PendingCleanup())
        {
            await workers.RemoveLeftoverAsync(run.Id, cancellationToken);
            if (run.Trigger == RunTrigger.App && run.Status is RunStatus.Running or RunStatus.SaveFailed)
            {
                apps.Recover(run);
            }
            else
            {
                RunWorkspace.Existing(options.Value.WorkPath, run.Id).Dispose();
                if (run.Status == RunStatus.CleanupFailed)
                {
                    runs.Save(run.Finish(RunStatus.Failed, error: "Worker cleanup completed after restarting Verk."));
                }
            }
        }
        runs.InterruptUnfinished();
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var runId in queue.ReadAllAsync(stoppingToken))
        {
            await executor.ExecuteAsync(runId, stoppingToken);
        }
    }
}
