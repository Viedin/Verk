using Verk.Host.Features.Runs;

namespace Verk.Host.Tests;

public sealed class AppLifecycleTests
{
    [Fact]
    public async Task AppWithWidgetPageStagesTheRouterAndKeepsBothPages()
    {
        await using var host = new TestHost();
        const string home = "@page \"/\"\n<Widget />";
        const string widget = "@page \"/widget\"\n<p>Counter</p>";
        var version = host.Jobs.Upload("Counter", "app.MapRazorComponents<App>();",
            new() { ["Home.razor"] = home, ["Widget.razor"] = widget });
        using var workspace = RunWorkspace.Create(host.WorkPath, version.Id);
        workspace.Stage(version, []);

        var project = Path.Combine(workspace.Work, "app");
        Assert.Contains("<Router", File.ReadAllText(Path.Combine(project, "App.razor")));
        Assert.Equal(home, File.ReadAllText(Path.Combine(project, "Pages", "Home.razor")));
        Assert.Equal(widget, File.ReadAllText(Path.Combine(project, "Pages", "Widget.razor")));
        Assert.True(File.Exists(Path.Combine(project, "FrameHosting.cs")));
        Assert.False(File.Exists(Path.Combine(project, "Widget.razor.cs")));
    }

    [Fact]
    public async Task DeploymentRequiresAPassingTestOfTheLatestVersion()
    {
        await using var host = new TestHost();
        var tested = host.TestedApp("Counter");
        var draft = host.Jobs.Upload("Counter", tested.Source, new() { ["Home.razor"] = "@page \"/\"\nChanged" });

        await Assert.ThrowsAsync<ApiProblem>(() => host.Apps.DeployAsync("Counter", tested.Id));
        await Assert.ThrowsAsync<ApiProblem>(() => host.Apps.DeployAsync("Counter", draft.Id));

        Assert.Null(host.Jobs.Find("Counter")!.Deployed);
        Assert.Empty(host.Runs.PendingCleanup());
    }

    [Fact]
    public async Task DeployStartStopAndDeleteOwnOneWorkerAtATime()
    {
        await using var host = new TestHost();
        var version = host.TestedApp("Counter");
        var workers = new List<TestWorker>();
        host.Workers.Create = (_, _) =>
        {
            var worker = new TestWorker();
            workers.Add(worker);
            return worker;
        };

        await host.Apps.DeployAsync("Counter", version.Id);
        await host.Apps.DeployAsync("Counter", version.Id);
        var running = await host.Apps.StartAsync("Counter");
        Assert.Equal("Running", running.Status);
        Assert.Equal("http://test.localhost:12345/", running.Url);
        Assert.False(Assert.Single(workers).Disposed);
        var run = Assert.Single(host.Runs.PendingCleanup());

        await host.Apps.StopAsync("Counter");
        var stopped = await host.Apps.StopAsync("Counter");
        Assert.Equal("Stopped", stopped.Status);
        Assert.Null(stopped.Url);
        Assert.True(workers[0].Disposed);
        Assert.Equal(RunStatus.Succeeded, host.Runs.Find(run.Id)!.Status);
        Assert.False(host.Jobs.Find("Counter")!.Deployed!.AppEnabled);

        await host.Apps.StartAsync("Counter");
        Assert.True(host.Jobs.Find("Counter")!.Deployed!.AppEnabled);
        Assert.Equal(2, workers.Count);
        host.Jobs.SaveDatabase("Counter", [1, 2, 3]);
        await host.Apps.DeleteAsync("Counter");
        Assert.True(workers[1].Disposed);
        Assert.Null(host.Jobs.Find("Counter"));
        Assert.Null(host.Jobs.ReadDatabase("Counter"));
        Assert.Empty(host.Runs.PendingCleanup());
        Assert.Empty(Directory.EnumerateDirectories(host.WorkPath));
    }

    [Fact]
    public async Task FailedReplacementRestartsThePreviousDeployment()
    {
        await using var host = new TestHost();
        var previous = host.TestedApp("Counter");
        await host.Apps.DeployAsync("Counter", previous.Id);
        var replacement = host.TestedApp("Counter");
        var failed = new TestWorker { Ready = Task.FromException(new InvalidOperationException("HTTP 500")) };
        host.Workers.Create = (run, _) => run.VersionId == replacement.Id ? failed : new();

        await Assert.ThrowsAsync<ApiProblem>(() => host.Apps.DeployAsync("Counter", replacement.Id));

        Assert.True(failed.Disposed);
        Assert.Equal(previous.Id, host.Jobs.Find("Counter")!.Deployed!.Id);
        Assert.Equal(previous.Id, Assert.Single(host.Runs.PendingCleanup()).VersionId);
        Assert.Equal("Running", host.Apps.Get("Counter").Status);
        Assert.Equal(RunStatus.Failed, Assert.Single(host.Runs.List(10),
            run => run.VersionId == replacement.Id && run.Trigger == RunTrigger.App).Status);
    }

    [Fact]
    public async Task StopCancelsPendingStartupWithoutRelaunchingThePreviousVersion()
    {
        await using var host = new TestHost();
        var previous = host.TestedApp("Counter");
        await host.Apps.DeployAsync("Counter", previous.Id);
        var replacement = host.TestedApp("Counter");
        var starting = new TestWorker { Ready = new TaskCompletionSource().Task };
        host.Workers.Create = (_, _) => starting;

        var deploy = host.Apps.DeployAsync("Counter", replacement.Id);
        Assert.Equal("Starting", host.Apps.Get("Counter").Status);
        var stopped = await host.Apps.StopAsync("Counter").WaitAsync(TimeSpan.FromSeconds(5));
        var error = await Assert.ThrowsAsync<ApiProblem>(() => deploy);

        Assert.Equal(409, error.Status);
        Assert.Equal("Stopped", stopped.Status);
        Assert.True(starting.Disposed);
        Assert.False(host.Jobs.Find("Counter")!.Deployed!.AppEnabled);
        Assert.Empty(host.Runs.PendingCleanup());
        Assert.Equal(RunStatus.Interrupted, Assert.Single(host.Runs.List(10),
            run => run.VersionId == replacement.Id && run.Trigger == RunTrigger.App).Status);
    }

    [Fact]
    public async Task StopCancelsActiveAndQueuedStartsButAllowsANewStart()
    {
        await using var host = new TestHost();
        var version = host.TestedApp("Counter");
        Assert.True(host.Jobs.Deploy("Counter", version.Id));
        host.Workers.Create = (_, _) => new TestWorker { Ready = new TaskCompletionSource().Task };

        var active = host.Apps.StartAsync("Counter");
        var queued = host.Apps.StartAsync("Counter");
        var stopped = await host.Apps.StopAsync("Counter").WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("Stopped", stopped.Status);
        await Assert.ThrowsAsync<ApiProblem>(() => active);
        await Assert.ThrowsAsync<ApiProblem>(() => queued);
        Assert.Equal(RunStatus.Interrupted, Assert.Single(host.Runs.List(10), run => run.Trigger == RunTrigger.App).Status);
        host.Workers.Create = (_, _) => new TestWorker();
        Assert.Equal("Running", (await host.Apps.StartAsync("Counter")).Status);
    }

    [Fact]
    public async Task StartupTimeoutStopsTheWorkerAndLeavesTheDraftUndeployed()
    {
        await using var host = new TestHost();
        var version = host.TestedApp("Counter");
        var worker = new TestWorker { Ready = new TaskCompletionSource().Task };
        host.Workers.Create = (_, _) => worker;

        var deploy = host.Apps.DeployAsync("Counter", version.Id);
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        var problem = await Assert.ThrowsAsync<ApiProblem>(() => deploy.WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Equal(503, problem.Status);
        Assert.True(worker.Disposed);
        Assert.Null(host.Jobs.Find("Counter")!.Deployed);
        Assert.Empty(host.Runs.PendingCleanup());
        Assert.Empty(Directory.EnumerateDirectories(host.WorkPath));
    }

    [Fact]
    public async Task CrashesAreDetectedWhileAnotherAppIsStillRestoring()
    {
        await using var host = new TestHost();
        foreach (var name in new[] { "Blocked", "Disabled", "Ready" })
        {
            var version = host.TestedApp(name);
            Assert.True(host.Jobs.Deploy(name, version.Id));
            if (name == "Disabled")
            {
                host.Jobs.SetAppEnabled(version.Id, false);
            }
        }
        var blocked = new TestWorker { Ready = new TaskCompletionSource().Task };
        var ready = new TestWorker();
        host.Workers.Create = (run, _) => run.JobId == "Blocked" ? blocked : ready;

        await host.Apps.StartAsync(CancellationToken.None);
        await UntilAsync(() => host.Apps.Describe("Ready").Status == "Running");
        Assert.Equal("Starting", host.Apps.Describe("Blocked").Status);
        Assert.Equal("Stopped", host.Apps.Describe("Disabled").Status);
        ready.Complete(42);
        host.Clock.Advance(TimeSpan.FromSeconds(2));
        await UntilAsync(() => host.Apps.Describe("Ready").Status == "Failed");

        Assert.Null(host.Apps.Describe("Ready").Url);
        Assert.True(ready.Disposed);
        Assert.Equal("Starting", host.Apps.Describe("Blocked").Status);
        await host.Apps.StopAsync("Blocked").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(blocked.Disposed);
        await host.Apps.StopAsync(CancellationToken.None);
        var crashed = Assert.Single(host.Runs.ListForJob("Ready", 2), run => run.Trigger == RunTrigger.App);
        Assert.Equal(RunStatus.Failed, crashed.Status);
        Assert.Equal(42, crashed.ExitCode);
        Assert.Empty(host.Runs.PendingCleanup());
    }

    [Fact]
    public async Task FailedStartupRemainsRecoverableUntilWorkerCleanupSucceeds()
    {
        await using var host = new TestHost();
        var version = host.TestedApp("Counter");
        Assert.True(host.Jobs.Deploy(version.JobId, version.Id));
        RunStatus? statusAtDisposal = null;
        host.Workers.FailCleanup = true;
        host.Workers.Create = (run, workspace) =>
        {
            File.WriteAllText(Path.Combine(workspace.Output, "database.db"), "uncommitted");
            return new TestWorker
            {
                Ready = Task.FromException(new InvalidOperationException("HTTP 500")),
                OnDispose = () =>
                {
                    statusAtDisposal = host.Runs.Find(run.Id)?.Status;
                    throw new InvalidOperationException("Worker still running");
                },
            };
        };

        await Assert.ThrowsAsync<ApiProblem>(() => host.Apps.StartAsync("Counter"));
        Assert.Equal(RunStatus.Queued, statusAtDisposal);
        var pending = Assert.Single(host.Runs.PendingCleanup());
        Assert.Equal(RunStatus.CleanupFailed, pending.Status);
        await Assert.ThrowsAsync<ApiProblem>(() => host.Apps.StartAsync("Counter"));
        Assert.Equal("Failed", host.Apps.Get("Counter").Status);
        Assert.Single(host.Runs.List(10), run => run.Trigger == RunTrigger.App);
        var workspace = RunWorkspace.Existing(host.WorkPath, pending.Id);
        Assert.True(Directory.Exists(workspace.Root));
        await Assert.ThrowsAsync<InvalidOperationException>(host.RecoverAsync);
        Assert.Equal(pending.Id, Assert.Single(host.Runs.PendingCleanup()).Id);

        host.Workers.FailCleanup = false;
        await host.RecoverAsync();
        Assert.Equal(pending.Id, Assert.Single(host.Workers.Removed));
        Assert.False(Directory.Exists(workspace.Root));
        Assert.Null(host.Jobs.ReadDatabase("Counter"));
        Assert.Empty(host.Runs.PendingCleanup());
        Assert.Equal(RunStatus.Failed, host.Runs.Find(pending.Id)!.Status);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
