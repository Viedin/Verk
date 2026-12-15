using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Verk.Host.Features.Jobs;

public sealed record JobInputs(List<string> Credentials, List<string> Variables, bool UsesEmail);

public static partial class JobSource
{
    public const int MaxLength = 256 * 1024;

    public const string ClientReference = "#:package Verk.Client@1.*";

    private const string LegacyReference = "#:package Kvarn.Client@1.*";

    public static bool UsesLegacyClient(string source) => ClientReferenceLine().Match(source).Groups["legacy"].Success;

    public static string Prepare(string source)
    {
        var text = source.TrimStart('\uFEFF').ReplaceLineEndings("\n");

        var match = ClientReferenceLine().Match(text);
        if (!match.Success)
        {
            return $"{ClientReference}\n\n{text}";
        }

        var directive = match.Groups["legacy"].Success ? LegacyReference : ClientReference;
        return string.Concat(text.AsSpan(0, match.Index), directive, text.AsSpan(match.Index + match.Length));
    }

    public static JobInputs Inspect(string source)
    {
        var credentials = new SortedSet<string>(StringComparer.Ordinal);
        var variables = new SortedSet<string>(StringComparer.Ordinal);
        var usesEmail = false;
        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var name = call.Expression switch
            {
                MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
                MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
                _ => null,
            };
            if (name == "SendEmailAsync")
            {
                usesEmail = true;
            }
            if (name is not ("Credential" or "Variable") ||
                call.ArgumentList.Arguments is not [{ Expression: LiteralExpressionSyntax literal }] ||
                literal.Token.Value is not string key || !KeyName.IsValid(key))
            {
                continue;
            }

            (name == "Credential" ? credentials : variables).Add(key);
        }

        return new([.. credentials], [.. variables], usesEmail);
    }

    public static string? Schedule(string source) =>
        ScheduleLine().Match(source) is { Success: true } match ? match.Groups[1].Value.Trim() : null;

    // Reserve room for the package line Verk prepends, including on source read-back.
    private static int MaxPreparedLength(bool legacy) =>
        MaxLength + (legacy ? LegacyReference : ClientReference).Length + 2;

    public static string? Problem(string prepared) =>
        prepared.Length > MaxPreparedLength(UsesLegacyClient(prepared)) ? $"The code is longer than {MaxLength / 1024} KB plus the client directive." :
        Schedule(prepared) is { } schedule && !JobSchedule.IsValid(schedule)
            ? $"The schedule '{schedule}' isn't a valid cron expression. Write five fields (minute, hour, day of month, month, day of week), like '// verk: schedule 0 8 * * 1-5'."
            : null;

    public static async Task<(string? Source, string? Problem)> ReadAsync(string? pasted, IFormFile? file)
    {
        if (file is { Length: > 0 })
        {
            // Bound the input bytes before decoding. Apply the same normalized character limit as pasted code.
            if (file.Length > 4L * MaxPreparedLength(legacy: true))
            {
                return (null, $"The file is larger than {MaxLength / 1024} KB.");
            }

            using var reader = new StreamReader(file.OpenReadStream());
            return Checked(await reader.ReadToEndAsync());
        }

        return pasted switch
        {
            null or "" => (null, "Paste the C# code or choose a .cs file."),
            _ => Checked(pasted),
        };
    }

    private static (string? Source, string? Problem) Checked(string source)
    {
        var prepared = Prepare(source);
        return Problem(prepared) is { } problem ? (null, problem) : (prepared, null);
    }

    [GeneratedRegex(@"^#:package\s+(?:Verk|(?<legacy>Kvarn))\.Client(@\S*)?[ \t]*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex ClientReferenceLine();

    [GeneratedRegex(@"^//[ \t]*(?:verk|kvarn):[ \t]*schedule[ \t]+(.+)$", RegexOptions.Multiline)]
    private static partial Regex ScheduleLine();
}
