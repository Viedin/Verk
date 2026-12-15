using Verk.Host.Features.Runs;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;

namespace Verk.Host.Tests;

public sealed class DatabaseRecoveryTests
{
    [Fact]
    public async Task MissingDatabasePreservesTheWorkspaceAcrossRetriesUntilRepaired()
    {
        await using var host = new TestHost();
        var version = host.TestedApp("Example");
        await host.Apps.DeployAsync(version.JobId, version.Id);
        var first = Assert.Single(host.Runs.PendingCleanup());
        var original = AddObservation(Path.Combine(RunWorkspace.Existing(host.WorkPath, first.Id).Output, "database.db"));
        await host.Apps.StopAsync(version.JobId);

        await host.Apps.StartAsync(version.JobId);
        var run = Assert.Single(host.Runs.PendingCleanup());
        var workspace = RunWorkspace.Existing(host.WorkPath, run.Id);
        var path = Path.Combine(workspace.Output, "database.db");
        Assert.Equal(original, File.ReadAllBytes(path));
        var updated = AddObservation(path);
        File.Move(path, path + ".backup");

        await Assert.ThrowsAsync<ApiProblem>(() => host.Apps.StopAsync(version.JobId));
        var failed = Assert.Single(host.Runs.PendingCleanup());
        Assert.Equal(RunStatus.SaveFailed, failed.Status);
        await Assert.ThrowsAsync<ApiProblem>(() => host.Apps.StopAsync(version.JobId));
        Assert.False(host.Apps.Recover(failed));
        Assert.Equal(original, host.Jobs.ReadDatabase(version.JobId));
        Assert.Equal(updated, File.ReadAllBytes(path + ".backup"));

        File.Move(path + ".backup", path);
        Assert.True(host.Apps.Recover(Assert.Single(host.Runs.PendingCleanup())));
        Assert.Equal(updated, host.Jobs.ReadDatabase(version.JobId));
        Assert.False(Directory.Exists(workspace.Root));
        Assert.Empty(host.Runs.PendingCleanup());
    }

    [Theory]
    [InlineData("")]
    [InlineData("-wal")]
    [InlineData("-journal")]
    public async Task RecoveryPreservesInvalidOrJournaledDatabases(string suffix)
    {
        await using var host = new TestHost();
        var (run, workspace) = InterruptedApp(host);
        var path = Path.Combine(workspace.Output, "database.db");
        AddObservation(path);
        File.WriteAllBytes(path + suffix, new byte[100]);

        Assert.False(host.Apps.Recover(run));
        Assert.Equal(RunStatus.SaveFailed, Assert.Single(host.Runs.PendingCleanup()).Status);
        Assert.Null(host.Jobs.ReadDatabase(run.JobId));
        Assert.True(File.Exists(path + suffix));
    }

    [Fact]
    public async Task RecoveryAllowsAnAppThatNeverCreatedADatabase()
    {
        await using var host = new TestHost();
        var (run, workspace) = InterruptedApp(host);

        Assert.True(host.Apps.Recover(run));
        Assert.Null(host.Jobs.ReadDatabase(run.JobId));
        Assert.Equal(RunStatus.Interrupted, host.Runs.Find(run.Id)?.Status);
        Assert.False(Directory.Exists(workspace.Root));
    }

    [Fact]
    public async Task ReplacementReceivesTheLastCommittedDatabase()
    {
        await using var host = new TestHost();
        var first = host.TestedApp("Example");
        await host.Apps.DeployAsync(first.JobId, first.Id);
        var originalRun = Assert.Single(host.Runs.PendingCleanup());
        var workspace = RunWorkspace.Existing(host.WorkPath, originalRun.Id);
        var updated = AddObservation(Path.Combine(workspace.Output, "database.db"));

        var next = host.TestedApp("Example");
        await host.Apps.DeployAsync(next.JobId, next.Id);

        var replacement = Assert.Single(host.Runs.PendingCleanup());
        Assert.Equal(next.Id, replacement.VersionId);
        Assert.Equal(RunStatus.Succeeded, host.Runs.Find(originalRun.Id)!.Status);
        Assert.False(Directory.Exists(workspace.Root));
        Assert.Equal(updated, host.Jobs.ReadDatabase(first.JobId));
        var newWorkspace = RunWorkspace.Existing(host.WorkPath, replacement.Id);
        Assert.Equal(updated, File.ReadAllBytes(Path.Combine(newWorkspace.Output, "database.db")));
    }

    [Fact]
    public async Task StartupRecoversOnlyTheDeployedWorkerAfterCleanup()
    {
        await using var host = new TestHost();
        var (run, workspace) = InterruptedApp(host);
        var updated = AddObservation(Path.Combine(workspace.Output, "database.db"));
        var version = host.Jobs.Find(run.JobId)!.Deployed!;
        var test = host.Runs.Create(version, RunTrigger.Test).Start();
        host.Runs.Save(test);
        var testWorkspace = RunWorkspace.Create(host.WorkPath, test.Id);
        File.WriteAllText(Path.Combine(testWorkspace.Output, "database.db"), "ignored");

        host.Workers.FailCleanup = true;
        await Assert.ThrowsAsync<InvalidOperationException>(host.RecoverAsync);
        Assert.Null(host.Jobs.ReadDatabase(run.JobId));
        Assert.True(Directory.Exists(workspace.Root));
        host.Workers.FailCleanup = false;
        await host.RecoverAsync();

        Assert.Equal(updated, host.Jobs.ReadDatabase(run.JobId));
        Assert.Equal(RunStatus.Interrupted, host.Runs.Find(run.Id)!.Status);
        Assert.Equal(RunStatus.Interrupted, host.Runs.Find(test.Id)!.Status);
        Assert.False(Directory.Exists(workspace.Root));
        Assert.False(Directory.Exists(testWorkspace.Root));
        Assert.Empty(host.Runs.PendingCleanup());
    }

    [Fact]
    public async Task HostShutdownSavesTheDatabaseAndKeepsTheAppEnabled()
    {
        await using var host = new TestHost();
        IHostedService manager = host.Apps;
        await manager.StartAsync(CancellationToken.None);
        var version = host.TestedApp("Example");
        await host.Apps.DeployAsync(version.JobId, version.Id);
        var run = Assert.Single(host.Runs.PendingCleanup());
        var workspace = RunWorkspace.Existing(host.WorkPath, run.Id);
        var updated = AddObservation(Path.Combine(workspace.Output, "database.db"));

        await manager.StopAsync(CancellationToken.None);

        Assert.Equal(updated, host.Jobs.ReadDatabase(version.JobId));
        Assert.True(host.Jobs.Find(version.JobId)?.Deployed?.AppEnabled);
        Assert.False(Directory.Exists(workspace.Root));
    }

    private static (Run, RunWorkspace) InterruptedApp(TestHost host)
    {
        var version = host.TestedApp("Example");
        Assert.True(host.Jobs.Deploy(version.JobId, version.Id));
        var run = host.Runs.Create(version, RunTrigger.App).Start();
        host.Runs.Save(run);
        return (run, RunWorkspace.Create(host.WorkPath, run.Id));
    }

    private static byte[] AddObservation(string path)
    {
        var connection = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
        using (var database = new SqliteConnection(connection.ToString()))
        {
            database.Open();
            using var command = database.CreateCommand();
            command.CommandText = "CREATE TABLE IF NOT EXISTS Observations (Value INTEGER); INSERT INTO Observations VALUES (1);";
            command.ExecuteNonQuery();
        }

        return File.ReadAllBytes(path);
    }
}
