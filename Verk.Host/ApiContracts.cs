namespace Verk.Api;

public sealed record JobSourceRequest(string Source, Dictionary<string, string>? Pages = null, string? ExpectedRevision = null)
{
    public const int MaxPages = 16;
    public const int MaxPageBytes = 256 * 1024;
}

public sealed record JobSourceInfo(
    string Name,
    int Version,
    bool IsDeployed,
    string Kind,
    string Source,
    Dictionary<string, string>? Pages,
    int? DraftVersion,
    string? Revision = null);

public sealed record JobInfo(
    string Name,
    int? DeployedVersion,
    int? DraftVersion,
    string? Schedule,
    DateTimeOffset? NextRunAt,
    RunInfo? LastRun,
    string Url,
    bool IsApp = false,
    string? AppStatus = null,
    bool IsWidget = false);

public sealed record AppInfo(string Name, string Status, string? Url, string? Error);

public sealed record RunInfo(
    string Id,
    string Job,
    int? Version,
    string Trigger,
    string Status,
    bool IsFinished,
    int? ExitCode,
    string? Error,
    DateTimeOffset QueuedAt,
    DateTimeOffset? FinishedAt,
    string Url);

public sealed record RunProgress(RunInfo Run, string Logs, int LogsLength, string? Result, string? Report = null);

public sealed record DeployResult(string Job, int Version, bool AlreadyDeployed, string Url, string? AppUrl = null);
