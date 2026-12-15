using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Verk.Client;

public sealed record ReportItem(
    string Title,
    string? Description = null,
    string? Url = null,
    string? Value = null,
    string? Link = null,
    string? LinkLabel = null,
    string? Badge = null);

public sealed record ReportPoint(string Label, double Value);

public sealed record ReportBlock(
    string Kind,
    string? Title = null,
    string? Text = null,
    string? Detail = null,
    ReportItem[]? Items = null,
    Dictionary<string, string?>[]? Rows = null,
    ReportPoint[]? Points = null);

public sealed record ReportWidget(string Html, JsonElement? Data = null, int Height = 274);

public sealed record ReportDocument(string Title, ReportBlock[] Blocks, ReportWidget? Widget = null)
{
    internal const int MaxRows = 1000;
    internal const int MaxPoints = 365;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
    };

    public static ReportDocument Parse(string json)
    {
        try
        {
            var report = JsonSerializer.Deserialize<ReportDocument>(json, Json)
                ?? throw new InvalidDataException("The report is empty. Publish at least one block or a widget.");
            report.Validate();
            return report;
        }
        catch (JsonException)
        {
            throw new InvalidDataException("The report JSON is invalid. Create it with job.Report or job.Widget and call PublishAsync.");
        }
    }

    internal string ToJson()
    {
        Validate();
        return JsonSerializer.Serialize(this, Json);
    }

    private void Validate()
    {
        Require(!string.IsNullOrWhiteSpace(Title), "Give the report a title.");
        Require(Blocks is { Length: <= 100 }, "Include an array of up to 100 blocks in the report.");
        Require(Blocks.Length > 0 || Widget is not null, "Include at least one report block or a widget.");

        if (Widget is not null)
        {
            Require(!string.IsNullOrWhiteSpace(Widget.Html), "Give the widget an HTML fragment.");
            Require(Widget.Html.Length <= 262_144, "Use up to 262,144 characters for the widget HTML.");
            Require(Widget.Height is >= 100 and <= 1000, "Set the widget height between 100 and 1,000 pixels.");
        }

        foreach (var block in Blocks)
        {
            switch (block?.Kind)
            {
                case "markdown":
                    Require(!string.IsNullOrWhiteSpace(block.Text), "Provide text for each Markdown block.");
                    Require(block.Text.Length <= 65_536, "Use up to 65,536 characters per Markdown block.");
                    break;
                case "metric":
                    Require(!string.IsNullOrWhiteSpace(block.Title) && !string.IsNullOrWhiteSpace(block.Text),
                        "Give each metric a label and a value.");
                    break;
                case "list":
                    Require(block.Items is { Length: <= MaxRows }, $"Provide a list of up to {MaxRows} items.");
                    Require(block.Items.All(item => !string.IsNullOrWhiteSpace(item?.Title)), "Give each list item a title.");
                    break;
                case "table":
                    Require(block.Rows is { Length: <= MaxRows }, $"Provide a table of up to {MaxRows} rows.");
                    Require(block.Rows.All(row => row is { Count: > 0 } && row.Keys.All(key => !string.IsNullOrWhiteSpace(key))),
                        "Give each table row at least one named column.");
                    Require(block.Rows.SelectMany(row => row.Keys).Distinct().Count() <= 32, "Use up to 32 columns per table.");
                    break;
                case "chart":
                    Require(!string.IsNullOrWhiteSpace(block.Title), "Give each chart a title.");
                    Require(block.Points is { Length: <= MaxPoints }, $"Provide a chart of up to {MaxPoints} points.");
                    Require(block.Points.All(point => !string.IsNullOrWhiteSpace(point?.Label) && double.IsFinite(point.Value)),
                        "Give each chart point a label and a finite number.");
                    break;
                default:
                    throw new InvalidDataException("Use Markdown, Metric, List, Table or Chart to add report blocks.");
            }
        }
    }

    private static void Require([DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid)
        {
            throw new InvalidDataException(message);
        }
    }
}
