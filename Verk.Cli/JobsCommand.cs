namespace Verk.Cli;

public static class JobsCommand
{
    public static async Task<int> RunAsync()
    {
        using var api = new VerkApi(CliConfig.Load());
        var jobs = await api.JobsAsync();

        if (jobs.Count == 0)
        {
            Console.WriteLine("Create a job with 'verk new <name>'. Add --widget for a snapshot or --app for a live server.");
            return 0;
        }

        string[][] rows =
        [
            ["NAME", "TYPE", "DEPLOYED", "DRAFT", "APP STATUS", "SCHEDULE", "NEXT RUN", "LAST RUN"],
            .. jobs.Select(job => new[]
            {
                job.Name,
                job.IsWidget ? "Widget" : job.IsApp ? "App" : "Job",
                job.DeployedVersion is { } deployed ? $"v{deployed}" : "-",
                job.DraftVersion is { } draft ? $"v{draft}" : "-",
                job.AppStatus ?? "-",
                job.Schedule ?? "-",
                job.NextRunAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "-",
                job.LastRun is { } last ? $"{last.Status} {last.QueuedAt.ToLocalTime():yyyy-MM-dd HH:mm}" : "-",
            }),
        ];

        var widths = Enumerable.Range(0, rows[0].Length).Select(column => rows.Max(row => row[column].Length)).ToArray();

        foreach (var row in rows)
        {
            Console.WriteLine(string.Join("  ", row.Select((cell, column) => cell.PadRight(widths[column]))).TrimEnd());
        }

        return 0;
    }
}
