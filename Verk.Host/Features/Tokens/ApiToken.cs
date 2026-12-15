using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Tokens;

[PrimaryKey(nameof(Id))]
[Index(nameof(Hash), IsUnique = true)]
public sealed class ApiToken
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Hash { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? LastUsedAt { get; set; }
}
