namespace Verk.Host.Features.Runs;

public static class RunDisplay
{
    public static string HistoryUrl(string range, RunPeriod? period, bool issues) =>
        $"runs?range={range}" + (period is null ? "" : $"&at={period.Key}") + (issues ? "&issues=true" : "");

    public static string Time(DateTimeOffset? value) =>
        value?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "–";

    public static string Version(Run run) => run.VersionNumber switch
    {
        null => "–",
        { } number when run.Trigger == RunTrigger.Test => $"v{number} · test",
        { } number when run.Trigger == RunTrigger.Schedule => $"v{number} · scheduled",
        { } number when run.Trigger == RunTrigger.App => $"v{number} · app",
        { } number => $"v{number}",
    };

    public static string Duration(TimeSpan? value) => value switch
    {
        null => "–",
        { TotalMinutes: < 1 } span => $"{span.TotalSeconds:0.0} s",
        { } span => $"{(int)span.TotalMinutes} min {span.Seconds} s",
    };
}
