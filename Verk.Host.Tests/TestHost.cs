using Verk.Client;
using Verk.Host.Features.Apps;
using Verk.Host.Features.Credentials;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Reports;
using Verk.Host.Features.Runs;
using Verk.Host.Features.Settings;
using Verk.Host.Features.Variables;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Verk.Host.Tests;

internal sealed class TestHost : IAsyncDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("verk-tests-");
    private readonly IHost host;

    public FakeTimeProvider Clock { get; } = new();
    public TestWorkers Workers { get; } = new();
    public string WorkPath => Path.Combine(root.FullName, "work");
    public EmailSettingsStore Mail => host.Services.GetRequiredService<EmailSettingsStore>();
    public CredentialStore Credentials => host.Services.GetRequiredService<CredentialStore>();
    public VariableStore Variables => host.Services.GetRequiredService<VariableStore>();
    public RunScheduler Scheduler => host.Services.GetServices<IHostedService>().OfType<RunScheduler>().Single();
    public JobActions Actions => host.Services.GetRequiredService<JobActions>();
    public JobStore Jobs => host.Services.GetRequiredService<JobStore>();
    public RunStore Runs => host.Services.GetRequiredService<RunStore>();
    public ReportStore Reports => host.Services.GetRequiredService<ReportStore>();
    public DashboardStore Dashboard => host.Services.GetRequiredService<DashboardStore>();
    public AppManager Apps => host.Services.GetRequiredService<AppManager>();
    public RunExecutor Executor => host.Services.GetRequiredService<RunExecutor>();

    public TestHost()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new());
        var data = root.CreateSubdirectory("data");
        var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(data.FullName, "kvarn.db"), Pooling = false };
        builder.Services.Configure<VerkOptions>(options =>
        {
            options.DataPath = data.FullName;
            options.MasterKeyPath = Path.Combine(root.FullName, "keys", "master.key");
            options.WorkPath = WorkPath;
        });
        builder.Services.AddDbContextFactory<VerkDbContext>(options => options.UseSqlite(connection.ToString()));
        builder.Services.AddCredentials().AddVariables().AddSettings().AddJobs().AddRuns().AddApps().AddReports();
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddSingleton<IWorkerRuntime>(Workers);
        host = builder.Build();
        using var database = host.Services.GetRequiredService<IDbContextFactory<VerkDbContext>>().CreateDbContext();
        database.Database.EnsureCreated();
    }

    public JobVersion TestedApp(string name)
    {
        var version = Jobs.Upload(name, "await app.RunAsync();", new() { ["Home.razor"] = "@page \"/\"" });
        Runs.Save(Runs.Create(version, RunTrigger.Test).Start().Finish(RunStatus.Succeeded, 0));
        return version;
    }

    public Run QueueInOrder(JobVersion version, RunTrigger trigger, int number)
    {
        var run = Run.Queue(version, trigger) with { Id = number.ToString("x32") };
        using var database = host.Services.GetRequiredService<IDbContextFactory<VerkDbContext>>().CreateDbContext();
        database.Runs.Add(run);
        database.RunOutputs.Add(new RunOutput { RunId = run.Id });
        database.SaveChanges();
        return run;
    }

    public async Task RecoverAsync()
    {
        using var processor = ActivatorUtilities.CreateInstance<RunProcessor>(host.Services);
        await processor.StartAsync(CancellationToken.None);
        await processor.StopAsync(CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        if (Apps.ExecuteTask is { IsCompleted: false })
        {
            await Apps.StopAsync(CancellationToken.None);
        }
        host.Dispose();
        root.Delete(recursive: true);
    }
}

internal sealed class TestWorkers : IWorkerRuntime
{
    public Func<Run, RunWorkspace, TestWorker> Create { get; set; } = (_, _) => new();
    public RunPayload? LastPayload { get; private set; }
    public Action? PrepareImage { get; set; }
    public bool FailCleanup { get; set; }
    public List<string> Removed { get; } = [];

    public Task<string> EnsureImageAsync(CancellationToken cancellationToken)
    {
        PrepareImage?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult("test-image");
    }

    public Task<IWorker> StartAsync(Run run, JobVersion version, RunWorkspace workspace, string image, RunPayload payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastPayload = payload;
        return Task.FromResult<IWorker>(Create(run, workspace));
    }

    public Task RemoveLeftoverAsync(string runId, CancellationToken cancellationToken)
    {
        if (FailCleanup)
        {
            throw new InvalidOperationException("Docker unavailable");
        }
        Removed.Add(runId);
        return Task.CompletedTask;
    }
}

internal sealed class TestWorker : IWorker
{
    private readonly TaskCompletionSource<int> exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<int> Exit => exit.Task;
    public Task Ready { get; init; } = Task.CompletedTask;
    public Action? OnDispose { get; init; }
    public bool Disposed { get; private set; }

    public void Complete(int exitCode) => exit.SetResult(exitCode);

    public Task WaitForHttpAsync(CancellationToken cancellationToken) => Ready.WaitAsync(cancellationToken);

    public Task<string> AddressAsync(CancellationToken cancellationToken) => Task.FromResult("http://test.localhost:12345/");

    public ValueTask DisposeAsync()
    {
        OnDispose?.Invoke();
        Disposed = true;
        exit.TrySetResult(0);
        return ValueTask.CompletedTask;
    }
}
