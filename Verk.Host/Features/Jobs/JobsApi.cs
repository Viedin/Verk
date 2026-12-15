using Verk.Api;

namespace Verk.Host.Features.Jobs;

public static class JobsApi
{
    public static IEndpointRouteBuilder MapJobsApi(this IEndpointRouteBuilder api)
    {
        api.MapGet("/jobs", (JobActions actions, HttpRequest request) => actions.List(request));
        api.MapGet("/jobs/{name}/source", (string name, string? version, JobActions actions, HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-store";
            return actions.GetSource(name, version ?? "deployed");
        });
        api.MapPost("/jobs/{name}/test", (string name, JobSourceRequest body, JobActions actions, HttpRequest request) =>
            Started(actions.Test(name, body, request)));
        api.MapPost("/jobs/{name}/deploy", (string name, JobSourceRequest body, JobActions actions, HttpRequest request) =>
            actions.DeployAsync(name, body, request));
        api.MapPost("/jobs/{name}/run", (string name, JobActions actions, HttpRequest request) =>
            Started(actions.Run(name, request)));

        return api;
    }

    private static IResult Started(RunInfo run) => Results.Accepted($"/api/runs/{run.Id}", run);
}
