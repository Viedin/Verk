using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Variables;

[PrimaryKey(nameof(Name))]
public sealed class Variable
{
    public required string Name { get; init; }

    public required string Value { get; set; }

    public required DateTimeOffset UpdatedAt { get; set; }
}
