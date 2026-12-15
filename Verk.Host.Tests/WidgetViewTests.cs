using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Verk.Client;
using Verk.Host.Features.Reports;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Verk.Host.Tests;

public sealed class WidgetViewTests
{
    [Theory]
    [InlineData(true, true, "/", "418", "allow-scripts allow-forms allow-same-origin")]
    [InlineData(false, true, "/widget", "274", "allow-scripts allow-forms allow-same-origin")]
    [InlineData(false, false, "/widget", "274", "allow-scripts")]
    [InlineData(true, false, "/", "418", "allow-scripts")]
    public async Task OnlyInteractiveDeskFramesAllowFormsOnTheWorkerOrigin(
        bool home, bool interactive, string path, string height, string sandbox)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        const string address = "http://verk-test.localhost:31234";
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(AppWidget.Address)] = address + "/",
            [nameof(AppWidget.Title)] = "Counter",
            [nameof(AppWidget.Home)] = home,
            [nameof(AppWidget.Interactive)] = interactive,
        });
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AppWidget>(parameters)).ToHtmlString());
        var frame = Assert.Single(new HtmlParser().ParseDocument(html).QuerySelectorAll("iframe"));
        Assert.Equal(address + path, frame.GetAttribute("src"));
        Assert.Equal("Counter", frame.GetAttribute("title"));
        Assert.Equal(height, frame.GetAttribute("height"));
        Assert.Equal(sandbox, frame.GetAttribute("sandbox"));
        Assert.Equal("no-referrer", frame.GetAttribute("referrerpolicy"));
    }

    [Theory]
    [InlineData("https://localhost:8443/", true)]
    [InlineData("https://localhost:8443/verk/", true)]
    [InlineData("http://localhost:8443/", false)]
    [InlineData("https://localhost:8444/", false)]
    [InlineData("https://other.localhost:8443/", false)]
    public void AppFramesRequireTheConfiguredDashboardOrigin(string baseUri, bool allowed)
    {
        var options = new VerkOptions { DashboardOrigin = new("https://localhost:8443") };
        Assert.Equal(allowed, options.CanEmbedApps(baseUri));
    }

    [Fact]
    public async Task JobMarkupAndTitleStayInsideTheSandboxedFrame()
    {
        const string title = """Weather" onload="bad()" data-test="injected""";
        const string html = """
            <style>body { color: red }</style>
            <p>Weather</p>
            </iframe><script>window.weather = true</script>
            """;

        var (frame, preview) = await Render(title, new(html, Height: 350));

        Assert.Equal(title, frame.GetAttribute("title"));
        Assert.False(frame.HasAttribute("onload"));
        Assert.Equal("350", frame.GetAttribute("height"));
        Assert.Equal("allow-scripts", frame.GetAttribute("sandbox"));
        Assert.Equal("no-referrer", frame.GetAttribute("referrerpolicy"));
        Assert.False(frame.HasAttribute("data-report-links"));
        Assert.False(frame.HasAttribute("src"));
        Assert.Equal("Weather", preview.QuerySelector("p")?.TextContent);
        Assert.Contains(preview.QuerySelectorAll("script"), script => script.TextContent.Contains("window.weather"));
    }

    [Fact]
    public async Task FramePolicyRestrictsAssetsAndDisallowsFormPostsAndBaseUrls()
    {
        var (_, preview) = await Render("Demo", new("<p>Widget</p>"));
        var policy = Assert.Single(preview.QuerySelectorAll("head meta[http-equiv='Content-Security-Policy']"));
        var directives = policy.GetAttribute("content")!.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains("default-src 'none'", directives);
        Assert.Contains("script-src 'unsafe-inline'", directives);
        Assert.Contains("style-src 'unsafe-inline'", directives);
        Assert.Contains("img-src data:", directives);
        Assert.Contains("font-src data:", directives);
        Assert.Contains("base-uri 'none'", directives);
        Assert.Contains("form-action 'none'", directives);
    }

    [Fact]
    public async Task RawReportDataCannotEndTheJsonScriptOrInsertMarkup()
    {
        var report = ReportDocument.Parse("""
            {
              "title": "News",
              "blocks": [],
              "widget": {
                "html": "<article></article>",
                "data": {"stories":[{"title":"</script><img src=x><script id=extra>bad()</script> & <b>News</b>"}]}
              }
            }
            """);

        var (frame, preview) = await Render(report.Title, report.Widget!);
        Assert.Equal("274", frame.GetAttribute("height"));
        Assert.Empty(preview.QuerySelectorAll("img, b, #extra"));
        var script = Assert.Single(preview.QuerySelectorAll("script#verk-data[type='application/json']"));
        using var data = JsonDocument.Parse(script.TextContent);
        Assert.Equal("</script><img src=x><script id=extra>bad()</script> & <b>News</b>",
            data.RootElement.GetProperty("stories")[0].GetProperty("title").GetString());
        Assert.Contains(preview.QuerySelectorAll("script"), element => element.TextContent.Contains("window.verk"));
    }

    [Fact]
    public async Task OnlyWebLinksFromThisReportsListItemsCanOpenFromTheWidget()
    {
        const string article = "https://example.com/read?a=1&b=2";
        const string discussion = "https://news.ycombinator.com/item?id=123";
        ReportBlock[] blocks =
        [
            new("list", Items: [new("News", Url: article, Link: discussion), new("Again", Url: article)]),
            new("list", Items: [new("Bad", Url: "javascript:alert(1)", Link: "/settings")]),
            new("metric", Text: "1", Title: "Total", Items: [new("Other", Url: "https://example.com/hidden")])
        ];
        var (frame, _) = await Render("News", new("""<a href="https://other.example/">Read</a>"""), blocks);

        Assert.Equal("allow-scripts", frame.GetAttribute("sandbox"));
        var links = JsonSerializer.Deserialize<string[]>(frame.GetAttribute("data-report-links")!);
        Assert.NotNull(links);
        Assert.Equal([article, discussion], links);
    }

    private static async Task<(IElement Frame, IDocument Preview)> Render(
        string title, ReportWidget widget, params ReportBlock[] blocks)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(WidgetView.Title)] = title,
            [nameof(WidgetView.Widget)] = widget,
            [nameof(WidgetView.Blocks)] = blocks,
        });
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<WidgetView>(parameters);
            return component.ToHtmlString();
        });
        var parser = new HtmlParser();
        var host = parser.ParseDocument(html);
        var frame = Assert.Single(host.QuerySelectorAll("body > iframe.dashboard-widget"));
        Assert.Empty(host.QuerySelectorAll("script, style, img, p, article, button, canvas"));
        return (frame, parser.ParseDocument(frame.GetAttribute("srcdoc")!));
    }
}
