using Verk.Host.Features.Jobs;

namespace Verk.Host.Features.Apps;

public static class AppsFeature
{
    public static IServiceCollection AddApps(this IServiceCollection services) =>
        services.AddSingleton<AppManager>().AddHostedService(provider => provider.GetRequiredService<AppManager>());

    public static IEndpointRouteBuilder MapApps(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/apps/{name}", (string name, AppManager apps, HttpRequest request) =>
            apps.Describe(name).Url is { } url ? Results.Redirect(url)
                : Results.Redirect($"{request.PathBase}/{JobSummary.ManagePath(name, isApp: true)}"));
        return endpoints;
    }

    public static IEndpointRouteBuilder MapAppsApi(this IEndpointRouteBuilder api)
    {
        api.MapGet("/apps/{name}", (string name, AppManager apps) => apps.Get(name));
        api.MapPost("/apps/{name}/start", (string name, AppManager apps) => apps.StartAsync(name));
        api.MapPost("/apps/{name}/stop", (string name, AppManager apps) => apps.StopAsync(name));
        return api;
    }
}
