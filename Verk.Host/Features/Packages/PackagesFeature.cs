namespace Verk.Host.Features.Packages;

public static class PackagesFeature
{
    public static IServiceCollection AddPackages(this IServiceCollection services) =>
        services.AddSingleton<PackageFeed>();

    public static IEndpointRouteBuilder MapPackages(this IEndpointRouteBuilder endpoints)
    {
        var nuget = endpoints.MapGroup("/nuget/v3");

        nuget.MapGet("/index.json", (HttpRequest request) => Results.Json(new
        {
            version = "3.0.0",
            resources = new[]
            {
                Resource(FlatBase(request), "PackageBaseAddress/3.0.0"),
                Resource(RegistrationBase(request), "RegistrationsBaseUrl"),
                Resource(RegistrationBase(request), "RegistrationsBaseUrl/3.0.0-rc"),
            },
        }));

        nuget.MapGet("/flat/{id}/index.json", (string id, PackageFeed feed) =>
            feed.Versions(id) is { Count: > 0 } versions ? Results.Json(new { versions }) : Results.NotFound());

        nuget.MapGet("/flat/{id}/{version}/{file}", (string id, string version, string file, PackageFeed feed) =>
            feed.Find(id, version) is { } package && file.Equals(package.FileName, StringComparison.OrdinalIgnoreCase)
                ? Results.File(package.Path, "application/octet-stream", package.FileName)
                : Results.NotFound());

        nuget.MapGet("/registration/{id}/index.json", (string id, PackageFeed feed, HttpRequest request) =>
        {
            var packages = feed.All.Where(package => package.LowerId == id.ToLowerInvariant()).ToList();

            if (packages is [])
            {
                return Results.NotFound();
            }

            var leaves = packages.Select(package => Leaf(package, request)).ToList();

            return Results.Json(new
            {
                count = 1,
                items = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["@id"] = $"{RegistrationBase(request)}{id.ToLowerInvariant()}/index.json#page",
                        ["count"] = leaves.Count,
                        ["lower"] = packages.Min(package => package.LowerVersion)!,
                        ["upper"] = packages.Max(package => package.LowerVersion)!,
                        ["items"] = leaves,
                    },
                },
            });
        });

        nuget.MapGet("/registration/{id}/{version}.json", (string id, string version, PackageFeed feed, HttpRequest request) =>
            feed.Find(id, version) is { } package ? Results.Json(Leaf(package, request)) : Results.NotFound());

        return endpoints;
    }

    private static Dictionary<string, object> Leaf(Package package, HttpRequest request)
    {
        var leafUrl = $"{RegistrationBase(request)}{package.LowerId}/{package.LowerVersion}.json";

        return new Dictionary<string, object>
        {
            ["@id"] = leafUrl,
            ["catalogEntry"] = new Dictionary<string, object>
            {
                ["@id"] = leafUrl,
                ["id"] = package.Id,
                ["version"] = package.Version,
                ["listed"] = true,
            },
            ["packageContent"] = $"{FlatBase(request)}{package.LowerId}/{package.LowerVersion}/{package.FileName}",
        };
    }

    private static Dictionary<string, string> Resource(string id, string type) => new() { ["@id"] = id, ["@type"] = type };

    private static string FlatBase(HttpRequest request) => ApiLinks.To(request, "nuget/v3/flat/");

    private static string RegistrationBase(HttpRequest request) => ApiLinks.To(request, "nuget/v3/registration/");
}
