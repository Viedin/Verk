using AngleSharp.Html.Parser;

namespace Verk.Client;

public static class Html
{
    public static string ToMarkdown(string html, Uri? baseUrl = null)
    {
        var document = new HtmlParser().ParseDocument(html);
        return new MarkdownWriter(baseUrl).Write(document.Body ?? document.DocumentElement);
    }
}
