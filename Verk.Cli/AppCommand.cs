using Verk.Host;

namespace Verk.Cli;

public static class AppCommand
{
    public static async Task<int> RunAsync(string name, bool start)
    {
        if (!KeyName.IsValid(name))
        {
            throw new CliException($"'{name}' isn't a valid app name. {KeyName.Rule} Use the name shown by 'verk jobs'.");
        }

        using var api = new VerkApi(CliConfig.Load());
        var app = await api.SetAppRunningAsync(name, start);
        if (app.Error is { } error)
        {
            throw new CliException($"{app.Name} {app.Status}: {error}");
        }

        Console.WriteLine($"{app.Name} {app.Status}");
        if (start && app.Url is { } url)
        {
            Console.WriteLine($"Open {url}");
        }

        return 0;
    }
}
