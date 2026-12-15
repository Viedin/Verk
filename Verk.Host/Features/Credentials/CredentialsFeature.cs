namespace Verk.Host.Features.Credentials;

public static class CredentialsFeature
{
    public static IServiceCollection AddCredentials(this IServiceCollection services) =>
        services.AddSingleton<CredentialStore>();
}
