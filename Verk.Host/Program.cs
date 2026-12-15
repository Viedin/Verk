using Verk.Host;
using Microsoft.AspNetCore.HttpOverrides;
using Verk.Host.Components;
using Verk.Host.Features.Apps;
using Verk.Host.Features.Assistants;
using Verk.Host.Features.Credentials;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Packages;
using Verk.Host.Features.Reports;
using Verk.Host.Features.Runs;
using Verk.Host.Features.Settings;
using Verk.Host.Features.Tokens;
using Verk.Host.Features.Variables;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost);
builder.Services.AddOptions<VerkOptions>()
    .BindConfiguration("Kvarn")
    .BindConfiguration(VerkOptions.Section)
    .Validate(options => options.DashboardOrigin is { IsAbsoluteUri: true, Scheme: "http" or "https" },
        "Set Verk:DashboardOrigin to the dashboard's HTTP or HTTPS origin.")
    .PostConfigure(options => options.ResolvePathsAgainst(builder.Environment.ContentRootPath));
builder.Services.AddVerkDatabase();
builder.Services.AddCredentials();
builder.Services.AddVariables();
builder.Services.AddSettings();
builder.Services.AddJobs();
builder.Services.AddRuns();
builder.Services.AddReports();
builder.Services.AddApps();
builder.Services.AddTokens();
builder.Services.AddPackages();
builder.Services.AddAssistants();

var app = builder.Build();

await app.MigrateVerkDatabaseAsync();
app.Services.GetRequiredService<CredentialStore>().EnsureMasterKey();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// Interactive app frames can use their own origin. Keep the dashboard out of those frames.
app.Use((context, next) =>
{
    context.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'none'; frame-src http://*.localhost:*";
    context.Response.Headers.XFrameOptions = "DENY";
    return next(context);
});
app.UseApiTokens();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapJobs();
app.MapApps();
app.MapPackages();

var api = app.MapGroup("/api").RequireApiToken().ReportProblems();
api.MapJobsApi();
api.MapAppsApi();
api.MapGuideApi();
api.MapRunsApi();
app.MapAssistants();
app.MapRazorComponents<App>();

await app.RunAsync();
