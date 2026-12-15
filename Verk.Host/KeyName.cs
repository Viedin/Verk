using System.Text.RegularExpressions;

namespace Verk.Host;

public static partial class KeyName
{
    public const string Pattern = "^[A-Za-z0-9][A-Za-z0-9_.-]*$";

    public const string Rule = "Names use letters, digits, '.', '-' or '_' and start with a letter or digit.";

    public static bool IsValid(string key) => ValidKey().IsMatch(key);

    public static string Require(string key) =>
        IsValid(key) ? key : throw new ArgumentException(Rule, nameof(key));

    [GeneratedRegex(Pattern)]
    private static partial Regex ValidKey();
}
