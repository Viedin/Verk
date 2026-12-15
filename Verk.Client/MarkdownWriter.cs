using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Verk.Client;

internal sealed partial class MarkdownWriter(Uri? baseUrl)
{
    private static readonly HashSet<string> Skipped =
    [
        "script", "style", "noscript", "template", "head", "svg", "canvas", "iframe", "object", "embed",
        "input", "button", "select", "textarea", "option", "dialog",
    ];

    private static readonly HashSet<string> PageChrome = ["nav", "header", "footer", "aside"];

    private static readonly HashSet<string> BlockElements =
    [
        "address", "article", "aside", "blockquote", "body", "details", "dd", "div", "dl", "dt", "fieldset", "figcaption",
        "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup", "hr", "li", "main", "nav",
        "ol", "p", "pre", "section", "summary", "table", "ul",
    ];

    private bool skipPageChrome;

    public string Write(IElement root, bool skipPageChrome = false)
    {
        this.skipPageChrome = skipPageChrome;

        List<Block> blocks = IsBlock(root) ? [.. BlockOf(root)] : [.. Text(Paragraph(Inline(root)))];
        return ExtraBlankLines().Replace(Join(blocks), "\n\n").Trim();
    }

    private List<Block> Blocks(IEnumerable<INode> nodes)
    {
        var blocks = new List<Block>();
        var inline = new StringBuilder();

        void Flush()
        {
            if (Paragraph(inline.ToString()) is { Length: > 0 } paragraph)
            {
                blocks.Add(new Block(paragraph, InterruptsParagraph: false));
            }

            inline.Clear();
        }

        foreach (var node in nodes)
        {
            if (node is IElement element && IsHidden(element))
            {
                continue;
            }

            if (node is IElement block && IsBlock(block))
            {
                Flush();
                blocks.AddRange(BlockOf(block));
            }
            else
            {
                inline.Append(Inline(node));
            }
        }

        Flush();
        return blocks;
    }

    private IEnumerable<Block> BlockOf(IElement element) => element.LocalName switch
    {
        "h1" or "h2" or "h3" or "h4" or "h5" or "h6" => Heading(element),
        "p" or "dt" or "summary" or "figcaption" => Text(Paragraph(Inline(element))),
        "pre" => Text(CodeBlock(element)),
        "blockquote" => Text(Quote(element)),
        "ul" => List(element, ordered: false),
        "ol" => List(element, ordered: true),
        "hr" => Text("---"),
        "table" => Text(Table(element) ?? Join(Blocks(element.ChildNodes))),
        _ => Blocks(element.ChildNodes),
    };

    private IEnumerable<Block> Heading(IElement heading) =>
        OneLine(Inline(heading)) is { Length: > 0 } text
            ? Text($"{new string('#', heading.LocalName[1] - '0')} {text}")
            : [];

    private static string CodeBlock(IElement pre)
    {
        var code = pre.TextContent.Trim('\n').TrimEnd();
        var language = (pre.QuerySelector("code") ?? pre).ClassList
            .Select(name => LanguageClass().Match(name))
            .FirstOrDefault(match => match.Success)?.Groups[1].Value ?? "";
        var fence = new string('`', Math.Max(3, LongestRun(code, '`') + 1));

        return $"{fence}{language}\n{code}\n{fence}";
    }

    private string Quote(IElement blockquote) =>
        string.Join('\n', Join(Blocks(blockquote.ChildNodes)).Split('\n').Select(line => line.Length == 0 ? ">" : "> " + line));

    private IEnumerable<Block> List(IElement list, bool ordered)
    {
        var number = int.TryParse(list.GetAttribute("start"), out var start) ? start : 1;
        var interruptsParagraph = !ordered || number == 1;
        var items = new List<string>();

        foreach (var item in list.Children.Where(child => child.LocalName == "li" && !IsHidden(child)))
        {
            var marker = ordered ? $"{number++}." : "-";
            var content = Join(Blocks(item.ChildNodes), tight: true);
            var indent = new string(' ', marker.Length + 1);
            var lines = content.Split('\n').Select((line, index) => index == 0 || line.Length == 0 ? line : indent + line);

            items.Add($"{marker} {string.Join('\n', lines)}".TrimEnd());
        }

        return items is [] ? [] : [new Block(string.Join('\n', items), interruptsParagraph)];
    }

    private string? Table(IElement table)
    {
        if (table.QuerySelector("table") is not null)
        {
            return null;
        }

        var rows = table.QuerySelectorAll("tr")
            .Select(row => row.Children.Where(cell => cell.LocalName is "th" or "td").Select(Cell).ToList())
            .Where(cells => cells.Count > 0)
            .ToList();

        if (rows is [])
        {
            return null;
        }

        var width = rows.Max(cells => cells.Count);
        string Row(List<string> cells) => "| " + string.Join(" | ", cells.Concat(Enumerable.Repeat("", width - cells.Count))) + " |";

        return string.Join('\n', [Row(rows[0]), Row([.. Enumerable.Repeat("---", width)]), .. rows.Skip(1).Select(Row)]);
    }

    private string Cell(IElement cell) => OneLine(Inline(cell)).Replace("|", "\\|");

    private string Inline(INode node) => node switch
    {
        IText text => Escape(Whitespace().Replace(text.Data, " ")),
        IElement element when IsHidden(element) => "",
        IElement element => element.LocalName switch
        {
            "br" => "\n",
            "strong" or "b" => Wrap(element, "**"),
            "em" or "i" => Wrap(element, "_"),
            "del" or "s" or "strike" => Wrap(element, "~~"),
            "code" or "kbd" or "samp" => InlineCode(element.TextContent),
            "a" => Link(element),
            "img" => Image(element),
            _ when IsBlock(element) => $" {Children(element)} ",
            _ => Children(element),
        },
        _ => "",
    };

    private string Children(INode node) => string.Concat(node.ChildNodes.Select(Inline));

    private string Wrap(IElement element, string marker)
    {
        var content = Children(element);
        var trimmed = content.Trim();

        return trimmed.Length == 0
            ? content
            : $"{(content.StartsWith(' ') ? " " : "")}{marker}{trimmed}{marker}{(content.EndsWith(' ') ? " " : "")}";
    }

    private static string InlineCode(string code)
    {
        code = Whitespace().Replace(code, " ");

        if (code.Trim().Length == 0)
        {
            return code;
        }

        var ticks = new string('`', LongestRun(code, '`') + 1);
        var padding = code.StartsWith('`') || code.EndsWith('`') ? " " : "";
        return $"{ticks}{padding}{code}{padding}{ticks}";
    }

    private string Link(IElement anchor)
    {
        var text = OneLine(Children(anchor));
        var url = Resolve(anchor.GetAttribute("href"));

        return (text, url) switch
        {
            ({ Length: 0 }, _) => "",
            (_, null) => text,
            _ when text == url => $"<{url}>",
            _ => $"[{text}]({url})",
        };
    }

    private string Image(IElement image)
    {
        var alt = OneLine(Escape(image.GetAttribute("alt") ?? ""));
        var source = Resolve(image.GetAttribute("src"));

        return source is null || source.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? alt : $"![{alt}]({source})";
    }

    private string? Resolve(string? reference)
    {
        reference = reference?.Trim();

        if (string.IsNullOrEmpty(reference) || reference.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var url = baseUrl is not null && Uri.TryCreate(baseUrl, reference, out var absolute) ? absolute.AbsoluteUri : reference;
        return url.Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29");
    }

    private bool IsHidden(IElement element) =>
        Skipped.Contains(element.LocalName)
        || element.HasAttribute("hidden")
        || element.GetAttribute("aria-hidden") == "true"
        || (skipPageChrome && IsPageChrome(element));

    private static bool IsPageChrome(IElement element) =>
        (PageChrome.Contains(element.LocalName) || element.GetAttribute("role") is "navigation" or "banner" or "contentinfo")
        && element.Closest("main, article, [role=main]") is null;

    private static bool IsBlock(IElement element) => BlockElements.Contains(element.LocalName);

    private static IEnumerable<Block> Text(string text) => text.Length == 0 ? [] : [new Block(text, InterruptsParagraph: false)];

    private static string Paragraph(string inline) =>
        string.Join("  \n", Spaces().Replace(inline, " ").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0));

    private static string OneLine(string inline) => Whitespace().Replace(inline, " ").Trim();

    private static string Join(List<Block> blocks, bool tight = false)
    {
        var markdown = new StringBuilder();

        for (var index = 0; index < blocks.Count; index++)
        {
            if (index > 0)
            {
                markdown.Append(tight && blocks[index].InterruptsParagraph ? "\n" : "\n\n");
            }

            markdown.Append(blocks[index].Text);
        }

        return markdown.ToString();
    }

    private static string Escape(string text) => MarkdownCharacter().Replace(text, @"\$0");

    private static int LongestRun(string text, char character)
    {
        int longest = 0, current = 0;

        foreach (var next in text)
        {
            current = next == character ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }

        return longest;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(" {2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExtraBlankLines();

    [GeneratedRegex(@"^(?:language|lang)-(.+)$")]
    private static partial Regex LanguageClass();

    [GeneratedRegex(@"[\\`*\[\]]|(?<![\p{L}\p{N}])_|_(?![\p{L}\p{N}])")]
    private static partial Regex MarkdownCharacter();

    private sealed record Block(string Text, bool InterruptsParagraph);
}
