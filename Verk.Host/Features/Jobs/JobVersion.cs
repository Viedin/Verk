using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Verk.Host.Features.Jobs;

[PrimaryKey(nameof(Id))]
[Index(nameof(JobId), nameof(Id))]
public sealed class JobVersion
{
    public required string Id { get; init; }

    public required string JobId { get; init; }

    public required int Number { get; init; }

    public required string Source { get; init; }

    // Older versions have keys inferred with regexes. Resolve access from the actual source.
    private JobInputs? inputs;
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public JobInputs Inputs => inputs ??= JobSource.Inspect(Source);

    public string? PagesJson { get; init; }

    public string? WidgetSource { get; init; }

    public bool IsWidget => WidgetSource is not null;

    public string Kind => IsWidget ? "Widget" : IsApp ? "App" : "Job";

    public bool IsApp => PagesJson is not null;

    public bool AppEnabled { get; set; }

    public Dictionary<string, string>? Pages =>
        WidgetSource is not null ? new() { ["Widget.razor"] = WidgetSource } :
        PagesJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(PagesJson);

    public bool Matches(string source, Dictionary<string, string>? pages) =>
        Source == JobSource.Prepare(source) && (PagesJson, WidgetSource) == JobPages.Serialize(pages);

    public required List<string> Credentials { get; init; }

    public required List<string> Variables { get; init; }

    public string? Schedule { get; init; }

    public required DateTimeOffset UploadedAt { get; init; }

    public DateTimeOffset? DeployedAt { get; set; }
}
