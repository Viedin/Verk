using System.Text.Json;

namespace Verk.Client;

public sealed partial class Job
{
    public Report Report(string title) => new(title, payload is null ? null : payload.ReportPath
        ?? throw new InvalidOperationException("Reports require a single-file job on a host that supports reports. Update the host and run the job again."));

    public Report Widget(string title, string html, object? data = null, int height = 274) =>
        Report(title).Widget(html, data, height);
}

public sealed class Report
{
    private readonly string title;
    private readonly string? path;
    private readonly List<ReportBlock> blocks = [];
    private ReportWidget? widget;

    internal Report(string title, string? path)
    {
        this.title = title;
        this.path = path;
    }

    public Report Markdown(string text) => Add(new("markdown", Text: text));

    public Report Metric(string label, object value, string? detail = null) =>
        Add(new("metric", label, value?.ToString(), detail));

    public Report List(IEnumerable<ReportItem> items, string? title = null) =>
        Add(new("list", title, Items: [.. items.Take(ReportDocument.MaxRows + 1)]));

    public Report List<T>(IEnumerable<T> items, Func<T, ReportItem> select, string? title = null) =>
        List(items.Select(select), title);

    public Report Table<T>(IEnumerable<T> rows, string? title = null) =>
        Add(new("table", title, Rows: [.. rows.Take(ReportDocument.MaxRows + 1).Select(TableRow)]));

    public Report Chart(string title, IEnumerable<(string Label, double Value)> points) =>
        Add(new("chart", title, Points: [.. points.Take(ReportDocument.MaxPoints + 1).Select(p => new ReportPoint(p.Label, p.Value))]));

    public Report Widget(string html, object? data = null, int height = 274)
    {
        widget = new(html, data is null ? null : JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web), height);
        return this;
    }

    public async Task PublishAsync()
    {
        var json = new ReportDocument(title, [.. blocks], widget).ToJson();
        if (path is null)
        {
            Console.WriteLine(json);
            return;
        }

        await File.WriteAllTextAsync(path, json);
    }

    private Report Add(ReportBlock block)
    {
        blocks.Add(block);
        return this;
    }

    private static Dictionary<string, string?> TableRow<T>(T row)
    {
        var element = JsonSerializer.SerializeToElement(row);
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Pass a list of objects with named properties to Table.");
        }

        return element.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.Object or JsonValueKind.Array => throw new InvalidDataException("Use flat table rows. Convert nested objects or arrays to text first."),
            _ => property.Value.ToString(),
        });
    }
}
