namespace Verk.Cli;

public static class RunCommand
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    public static async Task<int> RunAsync(JobFile job)
    {
        using var api = new VerkApi(CliConfig.Load());
        var run = await api.TestAsync(job.Name, job.Read());

        var action = job.Pages is null ? "Testing" : "Checking startup of";
        Console.Error.WriteLine($"{action} {job.Name} v{run.Version} on Verk: {run.Url}");

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, args) =>
        {
            args.Cancel = true;
            stop.Cancel();
        };

        try
        {
            return await FollowAsync(api, run.Id, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Console.Error.WriteLine($"Stopped watching. The run goes on: {run.Url}");
            return 130;
        }
    }

    private static async Task<int> FollowAsync(VerkApi api, string runId, CancellationToken cancellationToken)
    {
        var logsFrom = 0;

        while (true)
        {
            var progress = await api.RunAsync(runId, logsFrom, cancellationToken);
            Console.Write(progress.Logs);
            logsFrom = progress.LogsLength;

            if (progress.Run.IsFinished)
            {
                return Report(progress);
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    private static int Report(Verk.Api.RunProgress progress)
    {
        var run = progress.Run;

        if (progress.Report is not null)
        {
            Console.Error.WriteLine($"Report preview: {run.Url}#report");
        }

        if (progress.Result is { } result)
        {
            Console.Error.WriteLine("Result:");
            Console.WriteLine(result);
        }

        Console.Error.WriteLine(run.Status == "Succeeded"
            ? "Succeeded. Use 'verk deploy' with the same arguments to deploy."
            : $"{run.Status}: {run.Error ?? "see the log above."}");

        return run.Status == "Succeeded" ? 0 : 1;
    }
}
