using System.Text.Json;
using Verk.Client;

namespace Verk.Host.Tests;

[CollectionDefinition(nameof(ReportClientTests), DisableParallelization = true)]
public sealed class ReportClientCollection;

[Collection(nameof(ReportClientTests))]
public sealed class ReportClientTests
{
    [Fact]
    public async Task HostedReportPreservesBlockOrderAndOrdinaryResult()
    {
        var root = Directory.CreateTempSubdirectory("verk-report-");
        try
        {
            var payload = new RunPayload("run", Path.Combine(root.FullName, "result.json"),
                new Dictionary<string, string>(), new Dictionary<string, string>(), Path.Combine(root.FullName, "state.json"), null)
            {
                ReportPath = Path.Combine(root.FullName, "report.json"),
            };
            var job = await StartAsync(payload);
            var rows = new[] { new { App = "Fredy", Stars = 1711, Note = (string?)null } };
            await job.SetResultAsync(rows);
            await job.Report("Daily picks")
                .Markdown("**New** this morning")
                .Metric("Apps", rows.Length, "Today")
                .List(rows, row => new(row.App, Url: "https://example.com", Badge: "New"), "Highlights")
                .Table(rows)
                .Chart("Stars", [("Monday", 1700), ("Tuesday", 1711)])
                .Widget("<ol></ol>", rows, height: 310)
                .PublishAsync();

            var report = ReportDocument.Parse(await File.ReadAllTextAsync(payload.ReportPath));
            Assert.Equal("Daily picks", report.Title);
            var widget = Assert.IsType<ReportWidget>(report.Widget);
            Assert.Equal("<ol></ol>", widget.Html);
            Assert.Equal(310, widget.Height);
            Assert.Equal("Fredy", widget.Data!.Value[0].GetProperty("app").GetString());
            Assert.Equal(["markdown", "metric", "list", "table", "chart"], report.Blocks.Select(block => block.Kind));
            Assert.Equal("**New** this morning", report.Blocks[0].Text);
            Assert.Equal(new ReportBlock("metric", "Apps", "1", "Today"), report.Blocks[1]);
            Assert.Equal("Highlights", report.Blocks[2].Title);
            Assert.Equal(new ReportItem("Fredy", Url: "https://example.com", Badge: "New"), Assert.Single(report.Blocks[2].Items!));
            var row = Assert.Single(report.Blocks[3].Rows!);
            Assert.Equal("1711", row["Stars"]);
            Assert.Null(row["Note"]);
            Assert.Equal(new ReportPoint("Tuesday", 1711), report.Blocks[4].Points![1]);
            using var result = JsonDocument.Parse(await File.ReadAllTextAsync(payload.ResultPath));
            Assert.Equal(1711, result.RootElement[0].GetProperty("stars").GetInt32());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task LocalPublicationPrintsEmptyCollectionsAsJson()
    {
        var job = await StartAsync(null);
        var json = await PublishLocally(job.Report("No updates").List([]).Table<object>([]).Chart("Trend", []));
        Assert.DoesNotContain("null", json);
        Assert.DoesNotContain("widget", json);
        var report = ReportDocument.Parse(json);
        Assert.Null(report.Widget);
        Assert.Empty(report.Blocks[0].Items!);
        Assert.Empty(report.Blocks[1].Rows!);
        Assert.Empty(report.Blocks[2].Points!);
    }

    [Fact]
    public async Task StandaloneWidgetKeepsDataSeparateFromMarkup()
    {
        var job = await StartAsync(null);
        const string html = "<h1></h1>";
        const string headline = "</script><h1>News & weather</h1>";
        var json = await PublishLocally(job.Widget("News", html, new { TopStory = headline }));
        Assert.DoesNotContain("</script>", json);

        var report = ReportDocument.Parse(json);
        Assert.Equal("News", report.Title);
        Assert.Empty(report.Blocks);
        var widget = Assert.IsType<ReportWidget>(report.Widget);
        Assert.Equal(html, widget.Html);
        Assert.Equal(274, widget.Height);
        Assert.Equal(headline, widget.Data!.Value.GetProperty("topStory").GetString());
    }

    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    public async Task WidgetsAcceptHeightBoundariesAndMaximumMarkupWithoutData(int height)
    {
        var job = await StartAsync(null);
        var html = new string('x', 262_144);
        var json = await PublishLocally(job.Widget("Test", html, height: height));
        Assert.Equal(new ReportWidget(html, Height: height), ReportDocument.Parse(json).Widget);
    }

    [Theory]
    [InlineData(10, 99)]
    [InlineData(10, 1001)]
    [InlineData(262_145, 274)]
    [InlineData(0, 274)]
    public async Task InvalidWidgetsFailBothPublicationAndParsing(int length, int height)
    {
        var html = new string('x', length);
        var job = await StartAsync(null);
        var report = job.Report("Report").Metric("Count", 1).Widget(html, height: height);
        var document = new ReportDocument("Report", [new("metric", "Count", "1")], new(html, Height: height));

        await Assert.ThrowsAsync<InvalidDataException>(() => report.PublishAsync());
        Assert.Throws<InvalidDataException>(() => ReportDocument.Parse(JsonSerializer.Serialize(document)));
    }

    [Fact]
    public async Task BuilderRejectsInvalidInputBeforePublication()
    {
        var job = await StartAsync(null);
        var nested = new[] { new { Details = new[] { 1, 2 } } };
        Assert.Throws<InvalidDataException>(() => job.Report("Nested").Table(nested));
        await Assert.ThrowsAsync<InvalidDataException>(() => job.Report("Blank").PublishAsync());
        await Assert.ThrowsAsync<InvalidDataException>(() => job.Report("Trend").Chart("Stars", [("Today", double.NaN)]).PublishAsync());
        await Assert.ThrowsAsync<InvalidDataException>(() => job.Report("Long").List(Enumerable.Repeat(new ReportItem("Item"), 1001)).PublishAsync());
    }

    [Fact]
    public async Task MissingReportPathDoesNotFallBackToPrintingDataInHostedLogs()
    {
        var job = await StartAsync(new RunPayload("run", "/out/result.json", new Dictionary<string, string>(),
            new Dictionary<string, string>(), "/out/state.json", null));
        var problem = Assert.Throws<InvalidOperationException>(() => job.Report("Test"));
        Assert.Contains("Update the host", problem.Message);
    }

    [Fact]
    public void LimitsApplyToIncomingReportsEvenIfTheyBypassTheBuilder()
    {
        static ReportDocument Read(params ReportBlock[] blocks) =>
            ReportDocument.Parse(JsonSerializer.Serialize(new ReportDocument("Test", blocks)));

        var markdown = new ReportBlock("markdown", Text: new string('x', 65_536));
        var chart = new ReportBlock("chart", "Chart", Points: [.. Enumerable.Repeat(new ReportPoint("Day", 42), 365)]);
        var list = new ReportBlock("list", Items: [.. Enumerable.Repeat(new ReportItem("Item"), 1000)]);
        var table = new ReportBlock("table", Rows: [.. Enumerable.Range(0, 1000)
            .Select(i => new Dictionary<string, string?> { [$"Column{i % 32}"] = "One" })]);
        var blocks = Enumerable.Repeat(new ReportBlock("metric", "Count", "0"), 100).ToArray();

        Assert.Equal(4, Read(markdown, chart, list, table).Blocks.Length);
        Assert.Equal(100, Read(blocks).Blocks.Length);
        Assert.Throws<InvalidDataException>(() => Read(markdown with { Text = markdown.Text + "x" }));
        Assert.Throws<InvalidDataException>(() => Read(chart with { Points = [.. chart.Points!, new("Day", 42)] }));
        Assert.Throws<InvalidDataException>(() => Read(list with { Items = [.. list.Items!, new("Item")] }));
        Assert.Throws<InvalidDataException>(() => Read(table with { Rows = [.. table.Rows!, new() { ["Column0"] = "Two" }] }));
        table.Rows![0]["Extra"] = "Three";
        Assert.Throws<InvalidDataException>(() => Read(table));
        Assert.Throws<InvalidDataException>(() => Read([.. blocks, markdown]));
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("null")]
    [InlineData("""{"title":"Test","blocks":[]}""")]
    [InlineData("""{"title":"Test","blocks":[],"widget":{"html":" "}}""")]
    [InlineData("""{"title":"Test","blocks":[],"widget":{"html":null}}""")]
    [InlineData("""{"title":"Test","blocks":null,"widget":{"html":"<p>Text</p>"}}""")]
    [InlineData("""{"title":"Test","blocks":[null]}""")]
    [InlineData("""{"title":"Test","blocks":[{"kind":"list","items":[null]}]}""")]
    [InlineData("""{"title":"Test","blocks":[{"kind":"table","rows":[null]}]}""")]
    [InlineData("""{"title":"Test","blocks":[{"kind":"chart","title":"Trend","points":[{"label":"A"}]}]}""")]
    [InlineData("""{"title":"Test","blocks":[{"kind":"unknown"}]}""")]
    public void ParserRejectsMalformedReportsWithoutEchoingTheirContents(string input)
    {
        var problem = Assert.Throws<InvalidDataException>(() => ReportDocument.Parse(input));
        Assert.DoesNotContain("Test", problem.Message);
        Assert.Null(problem.InnerException);
    }

    private static async Task<string> PublishLocally(Report report)
    {
        using var output = new StringWriter();
        var original = Console.Out;
        try
        {
            Console.SetOut(output);
            await report.PublishAsync();
            return output.ToString();
        }
        finally
        {
            Console.SetOut(original);
        }
    }

    private static async Task<Job> StartAsync(RunPayload? payload)
    {
        var hosted = Environment.GetEnvironmentVariable(Job.HostedVariable);
        var input = Console.In;
        try
        {
            Environment.SetEnvironmentVariable(Job.HostedVariable, payload is null ? null : "1");
            Console.SetIn(new StringReader(payload?.ToJson() ?? ""));
            return await Job.StartAsync();
        }
        finally
        {
            Console.SetIn(input);
            Environment.SetEnvironmentVariable(Job.HostedVariable, hosted);
        }
    }
}
