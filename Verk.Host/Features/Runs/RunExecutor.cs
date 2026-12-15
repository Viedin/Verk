using Verk.Client;
using Verk.Host.Features.Credentials;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Settings;
using Verk.Host.Features.Variables;
using Microsoft.Extensions.Options;

namespace Verk.Host.Features.Runs;

public sealed class RunExecutor(
    RunStore runs,
    JobStore jobs,
    CredentialStore credentials,
    VariableStore variables,
    EmailSettingsStore email,
    IWorkerRuntime workers,
    TimeProvider clock,
    IOptions<VerkOptions> options,
    ILogger<RunExecutor> logger)
{
    public async Task<IWorker> LaunchAsync(Run run, JobVersion version, RunWorkspace workspace, string image, CancellationToken cancellationToken)
    {
        if (version.IsApp)
        {
            workspace.StageDatabase(jobs.ReadDatabase(version.JobId));
        }

        var payload = new RunPayload(
            run.Id,
            "/out/result.json",
            credentials.Resolve(version.Inputs.Credentials),
            variables.Resolve(version.Inputs.Variables),
            "/out/state.json",
            version.IsApp ? null : jobs.FindState(version.JobId)?.Value,
            version.Inputs.UsesEmail ? email.Resolve() : null)
        {
            DatabasePath = version.IsApp ? "/out/database.db" : null,
            ReportPath = version.IsApp ? null : "/out/report.json",
        };

        cancellationToken.ThrowIfCancellationRequested();
        return await workers.StartAsync(run, version, workspace, image, payload, cancellationToken);
    }

    public async Task ExecuteAsync(string runId, CancellationToken stoppingToken)
    {
        if (runs.Find(runId) is not { Status: RunStatus.Queued } queued)
        {
            return;
        }

        var run = queued.Start();
        runs.Save(run);
        if (jobs.FindVersion(run.VersionId) is not { } job)
        {
            runs.Save(run.Finish(RunStatus.Failed, error: "The job was deleted before the run started."));
            return;
        }

        var needsCleanup = false;
        try
        {
            var image = await workers.EnsureImageAsync(stoppingToken);
            using var workspace = RunWorkspace.Create(options.Value.WorkPath, run.Id);
            using var deadline = new CancellationTokenSource(options.Value.RunTimeout, clock);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, deadline.Token);
            int exitCode;
            needsCleanup = true;
            var worker = await LaunchAsync(run, job, workspace, image, timeout.Token);
            try
            {
                if (job.IsApp)
                {
                    await worker.WaitForHttpAsync(timeout.Token);
                    exitCode = 0;
                }
                else
                {
                    exitCode = await worker.Exit.WaitAsync(timeout.Token);
                }
            }
            finally
            {
                await worker.DisposeAsync();
                needsCleanup = false;
            }

            if (job.IsApp)
            {
                workspace.ReadDatabase();
            }

            var finished = exitCode == 0
                ? run.Finish(RunStatus.Succeeded, exitCode)
                : run.Finish(RunStatus.Failed, exitCode, $"The job exited with code {exitCode}.");
            runs.SaveCompleted(finished, workspace.ReadResult(), workspace.ReadState(),
                job.IsApp ? null : workspace.ReadReport(), requireWidget: job.IsWidget);
        }
        catch (Exception exception)
        {
            if (needsCleanup && await RemoveFailedWorkerAsync(run) is not null)
            {
                return;
            }

            if (exception is OperationCanceledException)
            {
                runs.Save(stoppingToken.IsCancellationRequested
                    ? run.Finish(RunStatus.Interrupted, error: "The host stopped during the run.")
                    : run.Finish(RunStatus.TimedOut, error: $"The run took longer than {options.Value.RunTimeout}."));
                return;
            }

            logger.LogError(exception, "Run {RunId} of {JobId} failed", run.Id, run.JobId);
            runs.Save(run.Finish(RunStatus.Failed, error: exception.Message));
        }
    }

    public async Task<Run?> RemoveFailedWorkerAsync(Run run, IWorker? worker = null)
    {
        if (worker is not null)
        {
            try
            {
                await worker.DisposeAsync();
                return null;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Retrying cleanup of failed worker {RunId}", run.Id);
            }
        }

        try
        {
            await workers.RemoveLeftoverAsync(run.Id, CancellationToken.None);
            return null;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not remove worker for {RunId}", run.Id);
            var pending = run.Finish(RunStatus.CleanupFailed, error: "Worker cleanup failed. Check Docker and restart Verk to retry.");
            runs.Save(pending);
            return pending;
        }
    }
}
