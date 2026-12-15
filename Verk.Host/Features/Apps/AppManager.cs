using System.Collections.Concurrent;
using Verk.Api;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Runs;
using Microsoft.Extensions.Options;

namespace Verk.Host.Features.Apps;

public sealed class AppManager(
    JobStore jobs,
    RunStore runs,
    RunLauncher launcher,
    RunExecutor executor,
    IWorkerRuntime workers,
    TimeProvider clock,
    IOptions<VerkOptions> options,
    IHostApplicationLifetime lifetime,
    ILogger<AppManager> logger) : BackgroundService
{
    private sealed record Server(Run Run, RunWorkspace Workspace, IWorker Worker);

    private sealed class Slot(string name)
    {
        public SemaphoreSlim Gate { get; } = new(1);
        private CancellationTokenSource? starts;
        public volatile AppInfo Info = new(name, "Stopped", null, null);
        public volatile Server? Server;
        public Run? Pending { get; set; }

        public CancellationTokenSource RegisterStart(CancellationToken host, CancellationToken stoppingToken)
        {
            lock (this)
            {
                starts ??= new CancellationTokenSource();
                return CancellationTokenSource.CreateLinkedTokenSource(host, stoppingToken, starts.Token);
            }
        }

        public void CancelStarts()
        {
            CancellationTokenSource? pending;
            lock (this)
            {
                pending = starts;
                starts = null;
            }
            using (pending)
            {
                pending?.Cancel();
            }
        }
    }

    private readonly ConcurrentDictionary<string, Slot> apps = new();

    public AppInfo Describe(string name) =>
        apps.TryGetValue(name, out var slot) ? slot.Info : new AppInfo(name, "Stopped", null, null);

    public AppInfo Get(string name)
    {
        RequireApp(name);
        return Describe(name);
    }

    public bool Recover(Run run)
    {
        var workspace = RunWorkspace.Existing(options.Value.WorkPath, run.Id, jobs.HasDatabase(run.JobId));
        if (jobs.Find(run.JobId)?.Deployed?.Id != run.VersionId)
        {
            workspace.Dispose();
            return true;
        }

        var slot = apps.GetOrAdd(run.JobId, key => new Slot(key));
        try
        {
            jobs.SaveDatabase(run.JobId, workspace.ReadDatabase());
            runs.Save(run.Finish(RunStatus.Interrupted, error: "The server stopped unexpectedly. The workspace was recovered."));
            slot.Pending = null;
            slot.Info = new AppInfo(run.JobId, "Stopped", null, null);
            workspace.Dispose();
            return true;
        }
        catch (Exception exception)
        {
            Preserve(slot, run, exception);
            return false;
        }
    }

    private void Preserve(Slot slot, Run run, Exception exception)
    {
        logger.LogError(exception, "Could not save {App}. Preserved the workspace for {Run}", run.JobId, run.Id);
        const string error = "Verk kept the unsaved workspace. Check the server log and fix the database before starting again.";
        slot.Pending = run.Finish(RunStatus.SaveFailed, error: exception.Message);
        slot.Info = new AppInfo(run.JobId, "Failed", null, error);
        runs.Save(slot.Pending);
    }

    private JobVersion RequireApp(string name) => jobs.Find(name)?.Deployed is { IsApp: true } version
        ? version
        : throw new ApiProblem(StatusCodes.Status404NotFound, $"There is no deployed app '{name}'. Test and deploy an app first.");

    public Task<AppInfo> StartAsync(string name) => ChangeAsync(name, async (slot, cancellationToken) =>
    {
        var version = RequireApp(name);
        if (slot.Server is { Worker.Exit.IsCompleted: true } || slot.Pending is not null)
        {
            await CloseAsync(slot);
        }

        if (slot.Server is null)
        {
            await LaunchAsync(slot, version, cancellationToken);
            jobs.SetAppEnabled(version.Id, true);
        }
    });

    public Task<AppInfo> StopAsync(string name) => ChangeAsync(name, async (slot, _) =>
    {
        var version = RequireApp(name);
        jobs.SetAppEnabled(version.Id, false);
        await CloseAsync(slot);
    }, cancelStartup: true);

    public Task DeleteAsync(string name) => ChangeAsync(name, async (slot, _) =>
    {
        await CloseAsync(slot, save: false);
        jobs.Delete(name);
    }, cancelStartup: true);

    public Task DeployAsync(string name, string versionId) => ChangeAsync(name, async (slot, cancellationToken) =>
    {
        var job = jobs.Find(name);
        if (job?.Latest.Id != versionId || !runs.PassedTest(versionId))
        {
            throw new ApiProblem(StatusCodes.Status409Conflict, "Test the latest draft successfully before deploying it.");
        }

        var version = job.Latest;
        if (job.Deployed?.Id == versionId && (!version.IsApp || slot.Server is { Worker.Exit.IsCompleted: false }))
        {
            return;
        }

        if (version.IsApp && launcher.ProblemWith(version) is { } problem)
        {
            throw new ApiProblem(StatusCodes.Status409Conflict, problem);
        }

        var previous = slot.Server is null ? null : job.Deployed;
        await CloseAsync(slot);
        try
        {
            if (version.IsApp)
            {
                await LaunchAsync(slot, version, cancellationToken);
            }

            if (job.Deployed?.Id == versionId)
            {
                jobs.SetAppEnabled(versionId, true);
            }
            else if (!jobs.Deploy(name, versionId))
            {
                throw new ApiProblem(StatusCodes.Status409Conflict, "The draft changed during deployment. Test the latest files first.");
            }
        }
        catch
        {
            if (slot.Pending is not null)
            {
                throw;
            }
            await CloseAsync(slot, save: false);
            if (previous is not null && !cancellationToken.IsCancellationRequested)
            {
                await LaunchAsync(slot, previous, cancellationToken);
            }
            throw;
        }
    });

    private async Task<AppInfo> ChangeAsync(string name, Func<Slot, CancellationToken, Task> action,
        bool cancelStartup = false, CancellationToken stoppingToken = default)
    {
        if (!KeyName.IsValid(name) || !jobs.Exists(name))
        {
            throw new ApiProblem(StatusCodes.Status404NotFound, $"There is no job or app '{name}'.");
        }

        var slot = apps.GetOrAdd(name, key => new Slot(key));
        if (cancelStartup)
        {
            slot.CancelStarts();
        }

        using var startup = cancelStartup ? null : slot.RegisterStart(lifetime.ApplicationStopping, stoppingToken);
        await slot.Gate.WaitAsync(stoppingToken);
        try
        {
            if (startup is { IsCancellationRequested: true })
            {
                throw new ApiProblem(StatusCodes.Status409Conflict, "App startup was cancelled.");
            }
            await action(slot, startup?.Token ?? CancellationToken.None);
            return slot.Info;
        }
        finally
        {
            slot.Gate.Release();
        }
    }

    private async Task LaunchAsync(Slot slot, JobVersion version, CancellationToken cancellationToken)
    {
        if (slot.Pending is not null)
        {
            throw new ApiProblem(StatusCodes.Status409Conflict, slot.Info.Error!);
        }

        if (launcher.ProblemWith(version) is { } problem)
        {
            slot.Info = new AppInfo(version.JobId, "Failed", null, problem);
            throw new ApiProblem(StatusCodes.Status409Conflict, problem);
        }

        var run = runs.Create(version, RunTrigger.App);
        slot.Info = new AppInfo(version.JobId, "Starting", null, null);
        RunWorkspace? workspace = null;
        IWorker? worker = null;
        try
        {
            var image = await workers.EnsureImageAsync(cancellationToken);
            workspace = RunWorkspace.Create(options.Value.WorkPath, run.Id);
            using var deadline = new CancellationTokenSource(options.Value.RunTimeout, clock);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
            worker = await executor.LaunchAsync(run, version, workspace, image, timeout.Token);
            await worker.WaitForHttpAsync(timeout.Token);
            var url = await worker.AddressAsync(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            var started = run.Start();
            runs.Save(started);
            slot.Server = new Server(started, workspace, worker);
            slot.Info = new AppInfo(version.JobId, "Running", url, null);
        }
        catch (Exception exception)
        {
            var interrupted = cancellationToken.IsCancellationRequested;
            var message = exception switch
            {
                _ when interrupted => "App startup was cancelled.",
                OperationCanceledException => "The app did not start in time. Check that Run.cs serves HTTP on the configured port.",
                _ => $"App startup failed. See the server log for {version.JobId}.",
            };
            if (!interrupted)
            {
                logger.LogError(exception, "App {Name} could not start", version.JobId);
            }

            if (workspace is not null && await executor.RemoveFailedWorkerAsync(run, worker) is { } pending)
            {
                slot.Pending = pending;
                slot.Info = new AppInfo(version.JobId, "Failed", null, pending.Error);
                throw new ApiProblem(StatusCodes.Status503ServiceUnavailable, pending.Error!);
            }
            workspace?.Dispose();
            runs.Save(run.Finish(interrupted ? RunStatus.Interrupted : RunStatus.Failed,
                error: !interrupted && exception is InvalidOperationException ? exception.Message : message));
            slot.Info = interrupted ? new AppInfo(version.JobId, "Stopped", null, null) : new AppInfo(version.JobId, "Failed", null, message);
            throw new ApiProblem(interrupted ? StatusCodes.Status409Conflict : StatusCodes.Status503ServiceUnavailable, message);
        }
    }

    private async Task CloseAsync(Slot slot, bool save = true)
    {
        if (slot.Pending is { } pending)
        {
            try
            {
                await workers.RemoveLeftoverAsync(pending.Id, CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not remove worker for {RunId}", pending.Id);
                throw new ApiProblem(StatusCodes.Status503ServiceUnavailable, slot.Info.Error!);
            }

            if (!save || pending.Status == RunStatus.CleanupFailed)
            {
                runs.Save(pending.Finish(RunStatus.Failed, error: save ? "Worker cleanup completed on retry." : "App deleted."));
                RunWorkspace.Existing(options.Value.WorkPath, pending.Id).Dispose();
                slot.Pending = null;
            }
            else if (!Recover(pending))
            {
                throw new ApiProblem(StatusCodes.Status409Conflict, slot.Info.Error!);
            }
        }

        var server = slot.Server;
        slot.Server = null;
        slot.Info = new AppInfo(slot.Info.Name, "Stopped", null, null);
        if (server is null)
        {
            return;
        }

        var run = server.Run;
        var workspace = server.Workspace;
        var exited = server.Worker.Exit.IsCompleted;
        try
        {
            await server.Worker.DisposeAsync();
            if (save)
            {
                jobs.SaveDatabase(run.JobId, workspace.ReadDatabase());
            }
        }
        catch (Exception exception)
        {
            Preserve(slot, run, exception);
            throw new ApiProblem(StatusCodes.Status500InternalServerError, slot.Info.Error!);
        }

        if (exited)
        {
            const string error = "The server exited unexpectedly. Check the server log and start it again.";
            slot.Info = new AppInfo(run.JobId, "Failed", null, error);
            runs.Save(run.Finish(RunStatus.Failed, await server.Worker.Exit, error));
        }
        else
        {
            runs.Save(run.Finish(RunStatus.Succeeded, await server.Worker.Exit));
        }
        workspace.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var restorations = jobs.List().Select(job => job.Deployed)
                .Where(version => version is { IsApp: true, AppEnabled: true })
                .Select(version => RestoreAsync(version!, stoppingToken));
            await Task.WhenAll(restorations.Append(MonitorAsync(stoppingToken)));
        }
        finally
        {
            await Task.WhenAll(apps.Values.Select(slot => RetireAsync(slot, stopping: true)));
        }
    }

    private async Task MonitorAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var slot in apps.Values)
            {
                if (slot.Server is { Worker.Exit.IsCompleted: true })
                {
                    await RetireAsync(slot, stopping: false);
                }
            }
        }
    }

    private async Task RestoreAsync(JobVersion version, CancellationToken stoppingToken)
    {
        try
        {
            await ChangeAsync(version.JobId, async (slot, cancellationToken) =>
            {
                if (slot.Server is null && jobs.Find(version.JobId)?.Deployed is { AppEnabled: true } deployed && deployed.Id == version.Id)
                {
                    await LaunchAsync(slot, version, cancellationToken);
                }
            }, stoppingToken: stoppingToken);
        }
        catch (ApiProblem exception)
        {
            logger.LogWarning("Cannot restore {App}: {Reason}", version.JobId, exception.Message);
        }
    }

    private async Task RetireAsync(Slot slot, bool stopping)
    {
        await slot.Gate.WaitAsync();
        try
        {
            if ((stopping && slot.Server is not null) || slot.Server is { Worker.Exit.IsCompleted: true })
            {
                await CloseAsync(slot);
            }
        }
        catch (ApiProblem exception)
        {
            logger.LogWarning("Cannot stop {App}: {Reason}", slot.Info.Name, exception.Message);
        }
        finally
        {
            slot.Gate.Release();
        }
    }
}
