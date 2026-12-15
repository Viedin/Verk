using System.Diagnostics;
using Verk.Client;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Packages;
using Microsoft.Extensions.Options;

namespace Verk.Host.Features.Runs;

public interface IWorker : IAsyncDisposable
{
    Task<int> Exit { get; }
    Task WaitForHttpAsync(CancellationToken cancellationToken);
    Task<string> AddressAsync(CancellationToken cancellationToken);
}

public interface IWorkerRuntime
{
    Task<string> EnsureImageAsync(CancellationToken cancellationToken);
    Task<IWorker> StartAsync(Run run, JobVersion version, RunWorkspace workspace, string image, RunPayload payload, CancellationToken cancellationToken);
    Task RemoveLeftoverAsync(string runId, CancellationToken cancellationToken);
}

public sealed class DockerRuntime(WorkerImage workerImage, PackageFeed packages, RunStore runs, IOptions<VerkOptions> options) : IWorkerRuntime
{
    public Task<string> EnsureImageAsync(CancellationToken cancellationToken) => workerImage.EnsureAsync(cancellationToken);

    public async Task<IWorker> StartAsync(Run run, JobVersion version, RunWorkspace workspace, string image, RunPayload payload, CancellationToken cancellationToken)
    {
        workspace.Stage(version, packages.Client);

        cancellationToken.ThrowIfCancellationRequested();
        return await WorkerContainer.StartAsync(run, workspace, image, payload, runs, options.Value, cancellationToken);
    }

    public async Task RemoveLeftoverAsync(string runId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var listed = await Process.RunAndCaptureTextAsync("docker",
            ["ps", "--all", "--quiet", "--filter", $"label=verk.run={runId}"], timeout.Token);
        if (listed.ExitStatus.ExitCode != 0)
        {
            throw new InvalidOperationException("Check that Docker is running before recovering unfinished runs.");
        }

        foreach (var container in listed.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var removed = await Process.RunAsync("docker", ["rm", "--force", container], silent: true, timeout.Token);
            if (removed.ExitCode != 0)
            {
                throw new InvalidOperationException($"Could not remove the previous worker for run {runId}.");
            }
        }

        await WorkerContainer.RemoveNetworkAsync(runId, timeout.Token);
    }
}
