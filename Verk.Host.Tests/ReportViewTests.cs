using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Verk.Client;
using Verk.Host.Features.Reports;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Verk.Host.Tests;

public sealed class ReportViewTests
{
    [Fact]
    public async Task MarkdownFormatsTextWithoutExecutingHtmlOrLoadingImages()
    {
        var view = await Render([new("markdown", Text: """
            # News

            **Today** [details](https://example.com/news) [unsafe](javascript:alert)

            - <script>alert(1)</script>
            - ![tracking](https://tracker.example/image)
            """)]);

        Assert.Equal("News", view.QuerySelector("h2")?.TextContent);
        Assert.Equal("Today", view.QuerySelector("strong")?.TextContent);
        Assert.Equal(2, view.QuerySelectorAll("li").Length);
        Assert.Contains("<script>alert(1)</script>", view.TextContent);
        Assert.Contains("unsafe", view.TextContent);
        Assert.Empty(view.QuerySelectorAll("script, img"));
        var link = Assert.Single(view.QuerySelectorAll("a"));
        Assert.Equal("https://example.com/news", link.GetAttribute("href"));
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
    }

    [Fact]
    public async Task DeepMarkdownStillDisplaysAsEncodedText()
    {
        var view = await Render([new("markdown", Text: new string('>', 500) + " <script>nested</script>")]);

        Assert.Contains("nested", view.TextContent);
        Assert.Empty(view.QuerySelectorAll("script"));
    }

    [Fact]
    public async Task ListAndTableEncodeContentAndOnlyLinkAbsoluteWebAddresses()
    {
        var view = await Render([
            new("list", Items: [
                new("Title", "<img src=x>", "javascript:alert", Link: "data:text/html,hi"),
                new("Site", Url: "https://example.com", Link: "http://example.com/docs", LinkLabel: "Docs", Badge: "New")
            ]),
            new("table", Rows: [
                new() { ["<b>"] = "file:///tmp", ["Site"] = "https://example.com/table" },
                new() { ["Later"] = "<em>more</em>" }
            ])
        ]);

        Assert.Empty(view.QuerySelectorAll("img, b, em"));
        Assert.Equal(["https://example.com/", "http://example.com/docs", "https://example.com/table"],
            view.QuerySelectorAll("a").Select(a => a.GetAttribute("href")));
        Assert.Contains("New", view.TextContent);
        Assert.Equal(["<b>", "Site", "Later"], view.QuerySelectorAll("th").Select(th => th.TextContent));
        Assert.Equal("<em>more</em>", view.QuerySelector("tbody tr:last-child td:last-child")?.TextContent);
    }

    [Fact]
    public async Task ConsecutiveMetricsShareAGroupAndRespectBlockOrder()
    {
        var view = await Render([
            new("metric", "Count", "10", "Up 3"),
            new("metric", "Total", "50"),
            new("list", Items: []),
            new("metric", "Latest", "2")
        ]);

        var groups = view.QuerySelectorAll("dl");
        Assert.Equal(2, groups.Length);
        Assert.Equal(["Count", "Total"], groups[0].QuerySelectorAll("dt").Select(dt => dt.TextContent));
        Assert.Equal(["10", "Up 3", "50"], groups[0].QuerySelectorAll("dd").Select(dd => dd.TextContent));
        Assert.Contains("No data", groups[0].NextElementSibling?.TextContent);
        Assert.Equal("Latest", groups[1].QuerySelector("dt")?.TextContent);
    }

    [Fact]
    public async Task ChartRendersFlatAndExtremeSeriesWithAccessibleValues()
    {
        var view = await Render([
            new("chart", "Flat", Points: [new("First", 1), new("Last", 1)]),
            new("chart", "Range", Points: [new("A", double.MinValue), new("B", 0), new("C", double.MaxValue)]),
            new("chart", "Single", Points: [new("Only", 7)])
        ]);

        Assert.Equal(["0,50 1000,50", "0,95 500,50 1000,5"],
            view.QuerySelectorAll("polyline").Select(line => line.GetAttribute("points")));
        Assert.Equal(5, view.QuerySelectorAll("details tbody tr").Length);
        Assert.Contains("Only", view.TextContent);
        Assert.Equal("7", view.QuerySelector("strong")?.TextContent);
    }

    private static async Task<IElement> Render(ReportBlock[] blocks)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(ReportView.Document)] = new ReportDocument("Test", blocks),
        });
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<ReportView>(parameters);
            return component.ToHtmlString();
        });
        var document = new HtmlParser().ParseDocument(html);
        return document.QuerySelector(".report-view")!;
    }
}
