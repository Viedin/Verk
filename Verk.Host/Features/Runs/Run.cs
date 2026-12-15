using Verk.Host.Features.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Runs;

public enum RunStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
    TimedOut,
    Interrupted,
    SaveFailed,
    CleanupFailed,
}

public enum RunTrigger
{
    Manual,
    Schedule,
    Test,
    App,
}

[PrimaryKey(nameof(Id))]
[Index(nameof(JobId), nameof(Id))]
public sealed record Run(
    string Id,
    string JobId,
    RunStatus Status,
    DateTimeOffset QueuedAt,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? FinishedAt = null,
    int? ExitCode = null,
    string? Error = null,
    string? VersionId = null,
    int? VersionNumber = null,
    RunTrigger Trigger = RunTrigger.Manual)
{
    public bool IsFinished => Status is not (RunStatus.Queued or RunStatus.Running);

    public TimeSpan? Duration => FinishedAt - StartedAt;

    public bool IsTest => Trigger == RunTrigger.Test;

    public static Run Queue(JobVersion version, RunTrigger trigger) =>
        new(Guid.CreateVersion7().ToString("N"), version.JobId, RunStatus.Queued, DateTimeOffset.UtcNow,
            VersionId: version.Id, VersionNumber: version.Number, Trigger: trigger);

    public Run Start() => this with { Status = RunStatus.Running, StartedAt = DateTimeOffset.UtcNow };

    public Run Finish(RunStatus status, int? exitCode = null, string? error = null) =>
        this with { Status = status, FinishedAt = DateTimeOffset.UtcNow, ExitCode = exitCode, Error = error };
}
