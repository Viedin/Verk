namespace Verk.Host.Features.Runs;

public static class RunsFeature
{
    public static IServiceCollection AddRuns(this IServiceCollection services) =>
        services
            .AddSingleton<RunStore>()
            .AddSingleton<RunQueue>()
            .AddSingleton<RunLauncher>()
            .AddSingleton<WorkerImage>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IWorkerRuntime, DockerRuntime>()
            .AddSingleton<RunExecutor>()
            .AddHostedService<RunProcessor>()
            .AddHostedService<RunScheduler>();
}
