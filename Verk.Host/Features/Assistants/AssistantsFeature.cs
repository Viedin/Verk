using Verk.Host.Features.Tokens;

namespace Verk.Host.Features.Assistants;

public static class AssistantsFeature
{
    public const string Path = "/mcp";

    private const string Instructions = """
        Verk runs single-file jobs and snapshot widgets (Run.cs and Widget.razor) on a schedule or on demand. Apps (a folder with Run.cs, Pages/Home.razor and optional other pages) are independent web servers that start on deployment.
        Before writing code, call get_job_guide. For updates, read the latest files with get_job_source using version "latest". Pass its revision to test_job as expectedRevision. On conflict, read again and merge pending work.
        Call test_job with the whole C# file in source and, for widgets and apps, the folder name in name and all Razor files in pages.
        Read the log, fix the code and test again until it succeeds. Deploy exactly the source and pages you tested.
        Tell the person which credentials and variables to set when a test reports them missing, and where.
        Ask the person before calling deploy_job, run_job, start_app or stop_app.
        """;

    public static IServiceCollection AddAssistants(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddMcpServer(options => options.ServerInstructions = Instructions)
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<VerkTools>();

        return services;
    }

    public static IEndpointRouteBuilder MapAssistants(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMcp(Path).RequireApiToken();
        return endpoints;
    }
}
