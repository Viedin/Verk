using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Verk.Api;

namespace Verk.Host.Features.Jobs;

public static partial class JobPages
{
    public static string? Problem(string program, IReadOnlyDictionary<string, string>? pages)
    {
        if (pages is null)
        {
            return null;
        }

        if (!IsWidget(pages) && JobSource.Schedule(program) is not null)
        {
            return "Remove the schedule line. Apps run continuously after deployment.";
        }

        if (pages.Count > JobSourceRequest.MaxPages)
        {
            return $"An app can have up to {JobSourceRequest.MaxPages} pages.";
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bytes = 0;
        foreach (var (name, source) in pages)
        {
            if (!PageName().IsMatch(name) || !names.Add(name))
            {
                return "Give each page a distinct name like Home.razor. Start with an uppercase letter and use up to 64 letters, digits or underscores.";
            }

            if (string.IsNullOrWhiteSpace(source))
            {
                return $"The page {name} is empty. Add some markup.";
            }

            bytes += Encoding.UTF8.GetByteCount(source);
            if (bytes > JobSourceRequest.MaxPageBytes)
            {
                return $"The pages together exceed {JobSourceRequest.MaxPageBytes / 1024} KB.";
            }
        }

        return IsWidget(pages) || pages.Keys.Contains("Home.razor", StringComparer.Ordinal)
            ? null : "Send Widget.razor alone for a widget or include Home.razor for an app.";
    }

    private static bool IsWidget(IReadOnlyDictionary<string, string> pages) =>
        pages.Count == 1 && pages.Keys.Single() == "Widget.razor";

    public static (string? PagesJson, string? WidgetSource) Serialize(Dictionary<string, string>? pages)
    {
        if (pages is null)
        {
            return (null, null);
        }

        static string Normalize(string source) => source.TrimStart('\uFEFF').ReplaceLineEndings("\n");

        if (IsWidget(pages))
        {
            return (null, Normalize(pages["Widget.razor"]));
        }

        var sorted = pages.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .ToDictionary(pair => pair.Key, pair => Normalize(pair.Value));
        return (JsonSerializer.Serialize(sorted), null);
    }

    [GeneratedRegex(@"\A[A-Z][A-Za-z0-9_]{0,63}\.razor\z")]
    private static partial Regex PageName();
}
