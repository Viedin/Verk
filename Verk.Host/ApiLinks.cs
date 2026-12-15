namespace Verk.Host;

public static class ApiLinks
{
    public static string To(HttpRequest request, string path) =>
        $"{request.Scheme}://{request.Host}{request.PathBase}/{path}";

    public static TBuilder ReportProblems<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (ApiProblem problem)
            {
                return Results.Problem(statusCode: problem.Status, title: problem.Message, detail: problem.Detail);
            }
        });
}

public sealed class ApiProblem(int status, string title, string? detail = null) : Exception(title)
{
    public int Status { get; } = status;

    public string? Detail { get; } = detail;

    public string Explanation => Detail is null ? Message : $"{Message} {Detail}";
}
