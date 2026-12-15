using System.Text.Json;
using Verk.Host.Features.Runs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Verk.Host.Tests;

public sealed class ResultViewTests
{
    [Fact]
    public async Task SmallResultsRemainTablesWithLinks()
    {
        var html = await Render("""[{"site":"https://example.org","count":1},{"count":2}]""");
        Assert.Contains("<th>Site</th>", html);
        Assert.Contains("href=\"https://example.org\"", html);
        Assert.Contains("<td>2</td>", html);
    }

    [Theory]
    [InlineData(33, 1)]
    [InlineData(1000, 11)]
    [InlineData(5000, 1)]
    public async Task OversizedOrSparseTablesUseBoundedPreview(int rows, int columns)
    {
        var json = JsonSerializer.Serialize(Enumerable.Range(0, rows)
            .Select(i => Enumerable.Range(0, columns).ToDictionary(j => $"column{(columns == 1 ? i : j)}", j => j)));
        var html = await Render(json);
        Assert.DoesNotContain("<table", html);
        Assert.Contains("<pre", html);
        if (json.Length > 32768)
        {
            Assert.Contains("Preview truncated", html);
            Assert.True(html.Length < 100_000);
        }
    }

    private static async Task<string> Render(string json)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(ResultView.Json)] = json });
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ResultView>(parameters)).ToHtmlString());
    }
}
