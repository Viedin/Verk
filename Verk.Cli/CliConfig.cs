using System.Text.Json;

namespace Verk.Cli;

public sealed record CliConfig(string Url, string Token)
{
    private static readonly string FilePath = Path.Combine(ConfigFolder(), "verk-cli", "config.json");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static CliConfig Load()
    {
        var saved = File.Exists(FilePath) ? JsonSerializer.Deserialize<CliConfig>(File.ReadAllText(FilePath), Json) : null;
        return Resolve(saved, Environment.GetEnvironmentVariable("VERK_URL"), Environment.GetEnvironmentVariable("VERK_TOKEN"));
    }

    internal static CliConfig Resolve(CliConfig? saved, string? url, string? token)
    {
        url = Normalize(string.IsNullOrWhiteSpace(url) ? saved?.Url ?? "" : url);
        if (string.IsNullOrWhiteSpace(token) && saved is not null)
        {
            if (url != Normalize(saved.Url))
            {
                throw new CliException("VERK_URL differs from the saved login. Set VERK_TOKEN for that host or sign in with 'verk login <url>'.");
            }
            token = saved.Token;
        }

        return url.Length == 0 || string.IsNullOrWhiteSpace(token)
            ? throw new CliException("You're not signed in. Run 'verk login <url>' with your Verk host's address first.")
            : new CliConfig(url, token);
    }

    public static string Normalize(string url) => url.Trim().TrimEnd('/');

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };

        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using var file = new FileStream(FilePath, options);
        JsonSerializer.Serialize(file, this, Json);
    }

    public static string Location => FilePath;

    private static string ConfigFolder() =>
        OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } xdg
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
}
