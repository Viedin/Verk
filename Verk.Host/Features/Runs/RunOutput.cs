using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Runs;

[PrimaryKey(nameof(RunId))]
public sealed class RunOutput
{
    public required string RunId { get; init; }

    public string Logs { get; set; } = "";

    public string? Result { get; set; }

    public string? State { get; set; }
}
