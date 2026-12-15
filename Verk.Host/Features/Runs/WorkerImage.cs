using System.Diagnostics;
using System.Security.Cryptography;

namespace Verk.Host.Features.Runs;

public sealed class WorkerImage(ILogger<WorkerImage> logger)
{
    private static readonly string Dockerfile = Path.Combine(AppContext.BaseDirectory, "Features", "Runs", "Worker.Dockerfile");

    private readonly SemaphoreSlim buildGate = new(1);
    private string? tag;

    public async Task<string> EnsureAsync(CancellationToken cancellationToken)
    {
        await buildGate.WaitAsync(cancellationToken);
        try
        {
            return tag ??= await FindOrBuildAsync(cancellationToken);
        }
        finally
        {
            buildGate.Release();
        }
    }

    private async Task<string> FindOrBuildAsync(CancellationToken cancellationToken)
    {
        var candidate = $"verk-worker:{Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Dockerfile, cancellationToken)))[..12]}";
        var inspect = await Process.RunAsync("docker", ["image", "inspect", candidate], silent: true, cancellationToken);

        if (inspect.ExitCode != 0)
        {
            logger.LogInformation("Building worker image {Image}", candidate);
            var build = await Process.RunAndCaptureTextAsync(
                "docker",
                ["build", "--tag", candidate, "--file", Dockerfile, Path.GetDirectoryName(Dockerfile)!],
                cancellationToken);

            if (build.ExitStatus.ExitCode != 0)
            {
                throw new InvalidOperationException($"Building the worker image failed:{Environment.NewLine}{build.StandardError}");
            }
        }

        return candidate;
    }
}
