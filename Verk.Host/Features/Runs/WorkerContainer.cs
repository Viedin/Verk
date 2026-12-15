using System.Diagnostics;
using Verk.Client;

namespace Verk.Host.Features.Runs;

public sealed class WorkerContainer : IWorker
{
    private readonly string runId;
    private readonly string name;
    private readonly bool app;
    private readonly Process process;

    public Task<int> Exit { get; }

    public static async Task<WorkerContainer> StartAsync(
        Run run, RunWorkspace workspace, string image, RunPayload payload, RunStore runs, VerkOptions options, CancellationToken cancellationToken)
    {
        if (payload.DatabasePath is null)
        {
            return new WorkerContainer(run, workspace, image, payload, runs, options);
        }

        var network = await Process.RunAsync("docker",
            ["network", "create", "--driver", "bridge", "--label", $"verk.run={run.Id}", $"verk-{run.Id}"],
            silent: true, cancellationToken);
        if (!network.Canceled && network.ExitCode != 0)
        {
            throw new InvalidOperationException("Docker could not create the app's network. Check Docker's network settings.");
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new WorkerContainer(run, workspace, image, payload, runs, options);
        }
        catch
        {
            await RemoveNetworkAsync(run.Id, CancellationToken.None);
            throw;
        }
    }

    private WorkerContainer(Run run, RunWorkspace workspace, string image, RunPayload payload, RunStore runs, VerkOptions options)
    {
        runId = run.Id;
        name = $"verk-{runId}";
        app = payload.DatabasePath is not null;
        var hosted = workspace.UsesLegacyClient ? "KVARN_HOSTED" : Job.HostedVariable;
        string[] publish = run.Trigger == RunTrigger.App ? ["--publish", "127.0.0.1::8080"] : [];
        string[] command = workspace.UsesProject
            ? ["dotnet", "run", "--project", "/work/app", "--artifacts-path", "/tmp/app-build", "--no-launch-profile"]
            : ["dotnet", "run", "--file", $"/work/{RunWorkspace.EntryFile}"];
        string[] environment = app ?
        [
            "--network", name, "--hostname", name,
            "--env", "ASPNETCORE_HTTP_PORTS=",
            "--env", "ASPNETCORE_URLS=http://0.0.0.0:8080",
            "--env", $"AllowedHosts={name}.localhost",
            "--env", $"VERK_DASHBOARD_ORIGIN={options.DashboardOrigin.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)}",
            "--env", "Logging__LogLevel__Microsoft.AspNetCore=Warning",
        ] : [];
        var startInfo = new ProcessStartInfo("docker",
        [
            "run", "--rm", "--interactive", "--init",
            "--name", name,
            "--label", $"verk.run={run.Id}",
            "--cap-drop", "ALL",
            "--security-opt", "no-new-privileges",
            "--memory", options.WorkerMemory,
            "--cpus", options.WorkerCpus,
            "--pids-limit", "512",
            "--env", $"{hosted}=1",
            "--volume", $"{workspace.Work}:/work{(workspace.UsesProject ? ":ro" : "")}",
            "--volume", $"{workspace.Output}:/out",
            .. environment, .. publish,
            image, .. command,
        ])
        {
            InheritedHandles = [],
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        process = Process.Start(startInfo) ?? throw new InvalidOperationException("Docker could not be started.");
        Exit = FollowAsync(runs, payload);
    }

    private async Task<int> FollowAsync(RunStore runs, RunPayload payload)
    {
        await using var log = new RunLog(runs, payload.RunId, payload.Credentials.Values.Append(payload.Smtp?.Password ?? ""));
        var writing = SendAsync(payload);
        await foreach (var line in process.ReadAllLinesAsync())
        {
            log.Append(line.Content);
        }

        await process.WaitForExitAsync();
        await writing;
        return process.ExitCode;
    }

    private async Task SendAsync(RunPayload payload)
    {
        using var input = process.StandardInput;
        try
        {
            await input.WriteAsync(payload.ToJson());
        }
        catch (IOException) when (process.HasExited)
        {
        }
    }

    public async Task WaitForHttpAsync(CancellationToken cancellationToken)
    {
        while (!Exit.IsCompleted)
        {
            await Task.WhenAny(Exit, Task.Delay(500, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            if (Exit.IsCompleted)
            {
                break;
            }

            var probe = await Process.RunAndCaptureTextAsync("docker",
                ["exec", name, "curl", "--silent", "--noproxy", "*", "--max-time", "10", "--output", "/dev/null",
                    "--write-out", "%{http_code}", "--header", $"Host: {name}.localhost", $"http://{name}:8080/"],
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (probe.ExitStatus.ExitCode != 0 || Exit.IsCompleted)
            {
                continue;
            }

            if (int.TryParse(probe.StandardOutput, out var status) && status is >= 200 and < 300)
            {
                return;
            }

            throw new InvalidOperationException($"The app returned HTTP {status} for GET /. Check Home.razor and the startup log.");
        }

        throw new InvalidOperationException($"The app exited with code {await Exit} before serving GET /. Check the log and end Run.cs with await app.RunAsync().");
    }

    public async Task<string> AddressAsync(CancellationToken cancellationToken)
    {
        var port = await Process.RunAndCaptureTextAsync("docker", ["port", name, "8080/tcp"], cancellationToken);
        var address = port.StandardOutput.Trim();
        const string prefix = "127.0.0.1:";
        return address.StartsWith(prefix, StringComparison.Ordinal) && ushort.TryParse(address.AsSpan(prefix.Length), out var number)
            ? $"http://{name}.localhost:{number}/"
            : throw new InvalidOperationException("Docker didn't publish an app port on loopback.");
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!process.HasExited)
            {
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                string[] stop = app ? ["stop", "--time", "8", name] : ["kill", name];
                var stopped = await Process.RunAsync("docker", stop, silent: true, grace.Token);
                if (stopped.ExitCode != 0 || await Task.WhenAny(Exit, Task.Delay(TimeSpan.FromSeconds(2))) != Exit)
                {
                    using var force = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                    var removed = await Process.RunAsync("docker", ["rm", "--force", name], silent: true, force.Token);
                    if (removed.ExitCode != 0 && !process.HasExited)
                    {
                        throw new InvalidOperationException($"Docker could not stop container {name}.");
                    }
                }
            }

            await Exit.WaitAsync(TimeSpan.FromSeconds(4));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
            process.Dispose();
            if (app)
            {
                await RemoveNetworkAsync(runId, CancellationToken.None);
            }
        }
    }

    public static async Task RemoveNetworkAsync(string runId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        while (!timeout.IsCancellationRequested)
        {
            var removed = await Process.RunAsync("docker", ["network", "rm", "--force", $"verk-{runId}"], silent: true, timeout.Token);
            if (removed.ExitCode == 0)
            {
                return;
            }

            await Task.Delay(200, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        throw new InvalidOperationException($"Docker could not remove network verk-{runId}.");
    }
}
