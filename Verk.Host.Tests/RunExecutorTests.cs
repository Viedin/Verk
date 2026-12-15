using Verk.Host.Features.Runs;

namespace Verk.Host.Tests;

public sealed class RunExecutorTests
{
    [Fact]
    public async Task JobTimeoutStartsAfterImagePreparation()
    {
        await using var host = new TestHost();
        var job = host.Jobs.Upload("Hello", "Console.WriteLine(1);");
        var run = host.Runs.Create(job, RunTrigger.Manual);
        host.Workers.PrepareImage = () => host.Clock.Advance(TimeSpan.FromMinutes(10));
        var worker = new TestWorker();
        host.Workers.Create = (_, _) => worker;

        var execution = host.Executor.ExecuteAsync(run.Id, CancellationToken.None);
        host.Clock.Advance(TimeSpan.FromMinutes(4));
        Assert.False(execution.IsCompleted);
        worker.Complete(0);
        await execution;

        Assert.Equal(RunStatus.Succeeded, host.Runs.Find(run.Id)!.Status);
        Assert.True(worker.Disposed);
    }

    [Fact]
    public async Task JobIsStillStoppedWhenExecutionExceedsTheTimeout()
    {
        await using var host = new TestHost();
        host.Workers.FailCleanup = true;
        var job = host.Jobs.Upload("Hello", "Console.WriteLine(1);");
        var run = host.Runs.Create(job, RunTrigger.Manual);
        var worker = new TestWorker();
        host.Workers.Create = (_, _) => worker;

        var execution = host.Executor.ExecuteAsync(run.Id, CancellationToken.None);
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        await execution.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(RunStatus.TimedOut, host.Runs.Find(run.Id)!.Status);
        Assert.True(worker.Disposed);
    }

    [Fact]
    public async Task StartupTestDiscardsDatabaseChanges()
    {
        await using var host = new TestHost();
        var version = host.Jobs.Upload("Example", "await app.RunAsync();", new() { ["Home.razor"] = "@page \"/\"" });
        var run = host.Runs.Create(version, RunTrigger.Test);
        var original = new byte[100];
        "SQLite format 3\0"u8.CopyTo(original);
        host.Jobs.SaveDatabase(version.JobId, original);
        var worker = new TestWorker();
        byte[]? staged = null;
        host.Workers.Create = (_, workspace) =>
        {
            var file = Path.Combine(workspace.Output, "database.db");
            staged = File.ReadAllBytes(file);
            using var stream = File.Open(file, FileMode.Append);
            stream.WriteByte(42);
            return worker;
        };

        await host.Executor.ExecuteAsync(run.Id, CancellationToken.None);

        Assert.Equal(original, staged);
        Assert.True(worker.Disposed);
        Assert.True(host.Runs.PassedTest(version.Id));
        Assert.Equal(original, host.Jobs.ReadDatabase(version.JobId));
        Assert.Empty(Directory.EnumerateDirectories(host.WorkPath));
    }
}
