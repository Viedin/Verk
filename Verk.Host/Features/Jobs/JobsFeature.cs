namespace Verk.Host.Features.Jobs;

public static class JobsFeature
{
    private const string MarkdownType = "text/markdown; charset=utf-8";

    public static IServiceCollection AddJobs(this IServiceCollection services) =>
        services
            .AddSingleton<JobStore>()
            .AddSingleton<JobSchedule>()
            .AddSingleton<JobGuide>()
            .AddSingleton<JobActions>();

    public static IEndpointRouteBuilder MapJobs(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"/{JobGuide.FileName}", Guide);
        return endpoints;
    }

    public static IEndpointRouteBuilder MapGuideApi(this IEndpointRouteBuilder api)
    {
        api.MapGet("/guide", Guide);
        return api;
    }

    private static IResult Guide(JobGuide guide, HttpRequest request) => Results.Text(guide.For(request), MarkdownType);
}
