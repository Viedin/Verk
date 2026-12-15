namespace Verk.Host.Features.Reports;

public static class ReportsFeature
{
    public static IServiceCollection AddReports(this IServiceCollection services) =>
        services.AddSingleton<ReportStore>().AddSingleton<DashboardStore>().AddSingleton<LibraryCatalog>();
}
