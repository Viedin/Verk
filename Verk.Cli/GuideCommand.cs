namespace Verk.Cli;

public static class GuideCommand
{
    public static async Task<int> RunAsync()
    {
        using var api = new VerkApi(CliConfig.Load());
        Console.Write(await api.GuideAsync());
        return 0;
    }
}
