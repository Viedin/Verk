using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Jobs;

[PrimaryKey(nameof(JobId))]
public sealed class AppDatabase
{
    public required string JobId { get; init; }

    public required byte[] Content { get; init; }
}
