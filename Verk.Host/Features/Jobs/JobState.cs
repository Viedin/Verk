using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Jobs;

[PrimaryKey(nameof(JobId))]
public sealed class JobState
{
    public required string JobId { get; init; }

    public required string Value { get; set; }

    public required string RunId { get; set; }

    public required DateTimeOffset SavedAt { get; set; }
}
