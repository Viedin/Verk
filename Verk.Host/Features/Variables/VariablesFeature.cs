namespace Verk.Host.Features.Variables;

public static class VariablesFeature
{
    public static IServiceCollection AddVariables(this IServiceCollection services) =>
        services.AddSingleton<VariableStore>();
}
