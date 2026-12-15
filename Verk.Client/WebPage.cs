using System.Net.Http.Headers;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Verk.Client;

public sealed class WebPage
{
    private static readonly HttpClient SharedClient = CreateClient();

    private readonly IDocument document;
    private readonly MarkdownWriter writer;

    private WebPage(Uri url, IDocument document)
    {
        Url = url;
        this.document = document;
        writer = new MarkdownWriter(BaseUrl(url, document));
    }

    public Uri Url { get; }

    public string Title => document.Title?.Trim() ?? "";

    public static async Task<WebPage> LoadAsync(string url, HttpClient? client = null, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme is not ("https" or "http"))
        {
            throw new ArgumentException($"'{url}' isn't a web address. Give a full URL that starts with https://.", nameof(url));
        }

        using var response = await (client ?? SharedClient).GetAsync(address, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"{address} answered {(int)response.StatusCode} {response.ReasonPhrase}.", inner: null, response.StatusCode);
        }

        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        return Parse(html, response.RequestMessage?.RequestUri ?? address);
    }

    public static WebPage Parse(string html, Uri url) => new(url, new HtmlParser().ParseDocument(html));

    public string ToMarkdown()
    {
        var main = MainContent();
        return writer.Write(main, skipPageChrome: main == document.Body);
    }

    public string ToMarkdown(string selector) =>
        document.QuerySelector(selector) is { } element
            ? writer.Write(element)
            : throw new KeyNotFoundException(
                $"Nothing on {Url} matches '{selector}'. Check the selector against the page's HTML. Parts that the page builds with JavaScript aren't there, because WebPage doesn't run scripts.");

    public IReadOnlyList<string> ToMarkdownAll(string selector) =>
        [.. document.QuerySelectorAll(selector).Select(element => writer.Write(element)).Where(markdown => markdown.Length > 0)];

    private IElement MainContent() =>
        document.QuerySelector("main, [role=main]")
        ?? document.QuerySelector("article")
        ?? document.Body
        ?? document.DocumentElement;

    private static Uri BaseUrl(Uri url, IDocument document) =>
        document.QuerySelector("base[href]")?.GetAttribute("href") is { } href && Uri.TryCreate(url, href, out var based)
            ? based
            : url;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Verk", "1.0"));
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9,*/*;q=0.8");
        return client;
    }
}
