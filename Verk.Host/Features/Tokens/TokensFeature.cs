namespace Verk.Host.Features.Tokens;

public static class TokensFeature
{
    private const string BearerPrefix = "Bearer ";

    public static IServiceCollection AddTokens(this IServiceCollection services) =>
        services.AddSingleton<TokenStore>();

    public static TBuilder RequireApiToken<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new RequiresApiToken());

    public static IApplicationBuilder UseApiTokens(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<RequiresApiToken>() is null || HasValidToken(context))
            {
                await next(context);
                return;
            }

            await Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "A valid access token is required.",
                    detail: "Send 'Authorization: Bearer <token>'. Create a token on the Access tokens page of the Verk dashboard.")
                .ExecuteAsync(context);
        });

    private static bool HasValidToken(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();

        return header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
            && context.RequestServices.GetRequiredService<TokenStore>().Verify(header[BearerPrefix.Length..].Trim());
    }

    private sealed class RequiresApiToken;
}
