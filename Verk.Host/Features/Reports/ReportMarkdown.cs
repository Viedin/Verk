using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Verk.Host.Features.Reports;

internal static class ReportMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();

    public static string? WebLink(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.AbsoluteUri : null;

    public static RenderFragment Render(string text) => builder =>
    {
        MarkdownDocument document;
        try
        {
            document = Markdown.Parse(text, Pipeline);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            // Deep nesting may exceed the parser's limit. The text is still useful.
            builder.AddContent(0, text);
            return;
        }

        Write(builder, document);
    };

    // Let Blazor encode every value, including any HTML in the job's input.
    private static void Write(RenderTreeBuilder builder, MarkdownObject node, int depth = 0)
    {
        if (depth > 128)
        {
            return;
        }

        var href = node switch
        {
            LinkInline { IsImage: false } link => WebLink(link.Url),
            AutolinkInline link => WebLink(link.Url),
            _ => null,
        };
        var tag = node switch
        {
            HeadingBlock heading => heading.Level == 1 ? "h2" : "h3",
            ParagraphBlock => "p",
            QuoteBlock => "blockquote",
            ListBlock list => list.IsOrdered ? "ol" : "ul",
            ListItemBlock => "li",
            EmphasisInline emphasis => emphasis.DelimiterCount == 2 ? "strong" : "em",
            CodeBlock => "pre",
            CodeInline => "code",
            LineBreakInline { IsHard: true } => "br",
            _ => href is null ? null : "a",
        };
        if (tag is not null)
        {
            builder.OpenElement(0, tag);
            if (href is not null)
            {
                builder.AddAttribute(1, "href", href);
                builder.AddAttribute(2, "target", "_blank");
                builder.AddAttribute(3, "rel", "noopener noreferrer");
            }
        }

        switch (node)
        {
            case ContainerBlock blocks:
                foreach (var block in blocks)
                {
                    Write(builder, block, depth + 1);
                }
                break;
            case LeafBlock { Inline: { } inline }:
                Write(builder, inline, depth + 1);
                break;
            case ContainerInline inlines:
                foreach (var child in inlines)
                {
                    Write(builder, child, depth + 1);
                }
                break;
            default:
                builder.AddContent(4, node switch
                {
                    LiteralInline literal => literal.Content.ToString(),
                    HtmlEntityInline entity => entity.Transcoded.ToString(),
                    AutolinkInline link => link.Url,
                    CodeBlock block => block.Lines.ToString(),
                    CodeInline code => code.Content,
                    LineBreakInline { IsHard: false } => " ",
                    _ => null,
                });
                break;
        }

        if (tag is not null)
        {
            builder.CloseElement();
        }
    }
}
