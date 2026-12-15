namespace Verk.Cli;

public static class DeployCommand
{
    public static async Task<int> RunAsync(JobFile job)
    {
        using var api = new VerkApi(CliConfig.Load());
        var deployed = await api.DeployAsync(job.Name, job.Read());

        if (deployed.AppUrl is { } url)
        {
            Console.WriteLine($"{job.Name} v{deployed.Version} is running. Open {url}");
        }
        else
        {
            Console.WriteLine(deployed.AlreadyDeployed
                ? $"{job.Name} v{deployed.Version} is already deployed: {deployed.Url}"
                : $"Deployed {job.Name} v{deployed.Version}: {deployed.Url}");
        }
        return 0;
    }
}
