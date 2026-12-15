using System.Text;

namespace Verk.Cli;

public static class LoginCommand
{
    public static async Task<int> RunAsync(string url)
    {
        url = CliConfig.Normalize(url);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https"))
        {
            throw new CliException($"'{url}' isn't a web address. Use the address you open Verk at, like https://verk.example.com.");
        }

        Console.Error.Write($"Paste an access token from {url}/tokens: ");
        var token = ReadSecret().Trim();

        if (token.Length == 0)
        {
            throw new CliException("No token given.");
        }

        var config = new CliConfig(url, token);

        using (var api = new VerkApi(config))
        {
            await api.JobsAsync();
        }

        config.Save();
        Console.WriteLine($"Signed in to {url}. Saved to {CliConfig.Location}.");
        return 0;
    }

    private static string ReadSecret()
    {
        if (Console.IsInputRedirected)
        {
            return Console.In.ReadLine() ?? "";
        }

        var secret = new StringBuilder();

        while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                secret.Length = Math.Max(0, secret.Length - 1);
            }
            else if (!char.IsControl(key.KeyChar))
            {
                secret.Append(key.KeyChar);
            }
        }

        Console.Error.WriteLine();
        return secret.ToString();
    }
}
