using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Verk.Host.Components;
using Verk.Host.Features.Apps;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Runs;
using Verk.Host.Features.Settings;
using Verk.Host.Features.Variables;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Verk.Host.Tests;

public sealed class DashboardPageTests : IAsyncDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("verk-pages-");
    private readonly WebApplicationFactory<App> host;
    private readonly HttpClient browser;

    public DashboardPageTests()
    {
        host = new WebApplicationFactory<App>().WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.PostConfigure<VerkOptions>(options =>
            {
                options.DataPath = Path.Combine(root.FullName, "data");
                options.MasterKeyPath = Path.Combine(root.FullName, "keys", "master.key");
                options.WorkPath = Path.Combine(root.FullName, "work");
            });
            services.AddSingleton<IWorkerRuntime, TestWorkers>();
        }));
        browser = host.CreateClient();
    }

    [Fact]
    public async Task DashboardUsesTheVerkIconForHomeAndTheBrowserTab()
    {
        var home = await Get("/");
        Assert.Equal("My desk · Verk", home.Title);
        var brand = Assert.Single(home.QuerySelectorAll("a.brand"));
        Assert.Equal("Verk", brand.TextContent.Trim());
        var icon = Assert.Single(home.QuerySelectorAll("link[rel=icon]")).GetAttribute("href");
        Assert.NotNull(icon);
        Assert.Equal(icon, brand.QuerySelector("img")?.GetAttribute("src"));
        using var response = await browser.GetAsync(icon);
        response.EnsureSuccessStatusCode();
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task LibraryPreviewsTheAppHomePageUnlessAWidgetIsDeployed()
    {
        browser.BaseAddress = new("http://127.0.0.1:5080");
        var jobs = host.Services.GetRequiredService<JobStore>();
        var runs = host.Services.GetRequiredService<RunStore>();
        var apps = host.Services.GetRequiredService<AppManager>();
        var pages = new Dictionary<string, string> { ["Home.razor"] = "@page \"/\"" };

        async Task<IElement> DeployAndPreview()
        {
            var version = jobs.Upload("Counter", "await app.RunAsync();", pages);
            runs.Save(runs.Create(version, RunTrigger.Test).Start().Finish(RunStatus.Succeeded));
            await apps.DeployAsync("Counter", version.Id);
            var library = await Get("/library");
            return Assert.Single(library.QuerySelectorAll(".library-picture[inert] iframe"));
        }

        var home = await DeployAndPreview();
        Assert.Equal("http://test.localhost:12345/", home.GetAttribute("src"));
        Assert.Equal("allow-scripts allow-same-origin", home.GetAttribute("sandbox"));
        Assert.Empty((await Get("/library?view=list")).QuerySelectorAll("iframe"));
        Assert.Empty((await Get("http://localhost/library")).QuerySelectorAll("iframe"));

        pages["Widget.razor"] = "@page \"/widget\"";
        var widget = await DeployAndPreview();
        Assert.Equal("http://test.localhost:12345/widget", widget.GetAttribute("src"));
        Assert.Equal("allow-scripts", widget.GetAttribute("sandbox"));

        await apps.StopAsync("Counter");
        Assert.Empty((await Get("/library")).QuerySelectorAll("iframe"));
    }

    [Fact]
    public async Task PinningFromTheHomePageOpensTheWidgetOnThisBrowsersDesk()
    {
        PublishWeather();
        var home = await Get("/");
        var library = await Get(Link(home, "Library", "nav"));
        Assert.NotNull(library.QuerySelector("a[href='reports/Weather']"));
        Assert.Empty(home.QuerySelectorAll("iframe"));

        var desk = await Submit(home, "/", "pin-Weather", new() { ["Input.Pin"] = "true" });
        var frame = Assert.Single(desk.QuerySelectorAll("iframe"));
        Assert.Equal("Local weather", frame.GetAttribute("title"));
        Assert.Null(frame.Closest("[inert]"));

        var editor = await Get(Link(desk, "Edit My desk"));
        Assert.NotNull(editor.QuerySelector("iframe")?.Closest("[inert]"));
        foreach (var target in new[] { "reports/Weather", "jobs/Weather" })
        {
            var selector = $"article a[href='{target}']";
            Assert.NotNull(desk.QuerySelector(selector)?.Closest("[hidden]"));
            Assert.Null(Assert.Single(editor.QuerySelectorAll(selector)).Closest("[inert], [hidden]"));
        }

        using var other = host.CreateClient();
        Assert.Empty(new HtmlParser().ParseDocument(await other.GetStringAsync("/")).QuerySelectorAll("iframe"));
    }

    [Fact]
    public async Task DeskTabsRememberSelectionAndLibraryFormsKeepTheirOriginalTarget()
    {
        PublishWeather();
        var home = await Get("/");
        var newDesk = Link(home, "New desk");
        var work = await Submit(await Get(newDesk), newDesk, "save-desk", new()
        {
            ["Input.Name"] = "Work", ["Input.CopyId"] = "",
        });
        Assert.Equal("Work · Verk", work.Title);
        Assert.Equal("Work", work.QuerySelector(".desk-tabs [aria-current]")?.TextContent.Trim());
        Assert.Equal(work.Title, (await Get("/")).Title);
        var library = await Get("/library");
        Assert.NotNull(library.QuerySelector("button[title='Pin to Work']"));

        var original = await Get(Link(work, "My desk", ".desk-tabs"));
        await Submit(library, "/library", "pin-Weather", new() { ["Input.Pin"] = "true" });
        Assert.Empty((await Get("/")).QuerySelectorAll("iframe"));
        var pinned = await Get(Link(original, "Work"));
        Assert.Single(pinned.QuerySelectorAll("iframe"));
        Assert.Null(pinned.QuerySelector(".desk-choices .pin-button"));
        var copy = Link(pinned, "New desk");
        var source = await Get(copy);
        var id = Assert.Single(source.QuerySelectorAll("option"), o => o.TextContent == "Copy Work").GetAttribute("value")!;
        var copied = await Submit(source, copy, "save-desk", new() { ["Input.Name"] = "Focus", ["Input.CopyId"] = id });
        Assert.Single(copied.QuerySelectorAll("iframe"));
        var rename = Link(copied, "Rename");
        var renamed = await Submit(await Get(rename), rename, "save-desk", new() { ["Input.Name"] = "Studio" });
        Assert.Equal("Studio · Verk", renamed.Title);
        Assert.Single(renamed.QuerySelectorAll("iframe"));
        Assert.Equal(["My desk", "Work", "Studio"], renamed.QuerySelectorAll(".desk-tabs a:not(.desk-new)").Select(a => a.TextContent.Trim()));
    }

    [Fact]
    public async Task SavingFromTheRootAfterSwitchingTabsStillUpdatesTheDisplayedDesk()
    {
        PublishWeather();
        var home = await Get("/");
        var pin = home.QuerySelector("input[value='pin-Weather']")!.Closest("form")!;
        var target = Link(home, "My desk", ".desk-tabs");
        Assert.Equal(target, pin.GetAttribute("action"));
        await Submit(home, target, "pin-Weather", new() { ["Input.Pin"] = "true" });
        var editor = await Get("/");
        var field = editor.QuerySelector("input[name='Changes.Layout']")!;
        Assert.Equal(target, field.Closest("form")!.GetAttribute("action"));
        field.SetAttribute("value", """[{"JobId":"Weather","Removed":true}]""");

        var create = Link(editor, "New desk");
        var copy = await Submit(await Get(create), create, "save-desk", new()
        {
            ["Input.Name"] = "Copy", ["Input.CopyId"] = "0",
        });
        var cleared = await Submit(editor, target, "save-layout", []);
        Assert.Empty(cleared.QuerySelectorAll("iframe"));
        Assert.Single((await Get(Link(copy, "Copy"))).QuerySelectorAll("iframe"));
    }

    [Fact]
    public async Task CompareFromHistoryShowsTheSelectedAndPreviousPublications()
    {
        PublishWeather();
        var report = await Get("/reports/Weather");
        var earlier = await Get(Link(report, "← Previous"));
        var page = await Get(Link(earlier, "Compare"));
        var snapshots = page.QuerySelectorAll("iframe").Select(frame =>
            new HtmlParser().ParseDocument(frame.GetAttribute("srcdoc")!).Body!.TextContent.Trim());
        Assert.Equal(["Rain", "Cloudy"], snapshots);
    }

    [Fact]
    public async Task MissingSettingsLinkToPrefilledFormsUntilTheValueIsSaved()
    {
        host.Services.GetRequiredService<JobStore>().Upload("Forecast", """
            var job = await Verk.Client.Job.StartAsync();
            var token = job.Credential("weather.token");
            var city = job.Variable("weather.city");
            """);

        var overview = await Get("/settings");
        var credentials = await Get(Link(overview, "Set credential weather.token"));
        var variables = await Get(Link(overview, "Set variable weather.city"));
        Assert.Equal("weather.token", credentials.QuerySelector("input[name='Input.Name']")?.GetAttribute("value"));
        Assert.Equal("weather.city", variables.QuerySelector("input[name='Input.Name']")?.GetAttribute("value"));

        await Submit(variables, "/variables", "save-variable", new()
        {
            ["Input.Name"] = "weather.city", ["Input.Value"] = "Stockholm",
        });
        var updated = await Get("/settings");
        Assert.DoesNotContain("weather.city", updated.Body!.TextContent);
        Assert.Contains("weather.token", updated.Body.TextContent);
    }

    [Fact]
    public async Task EmailSetupSavesAndRemovesTheAccountWithoutReturningThePassword()
    {
        var overview = await Get("/settings");
        Assert.Empty(overview.QuerySelectorAll("input[type=password]"));
        var link = Assert.Single(overview.QuerySelectorAll("a[href='settings/email']"));
        var email = await Get(link.GetAttribute("href")!);
        var saved = await Submit(email, "/settings/email", "save-email", new()
        {
            ["Input.Host"] = "mail.example.org", ["Input.Port"] = "587", ["Input.From"] = "hello@example.org",
            ["Input.Username"] = "sender", ["Input.Password"] = "example-test-password",
        });

        var mail = host.Services.GetRequiredService<EmailSettingsStore>();
        Assert.Equal("example-test-password", mail.Resolve()?.Password);
        Assert.DoesNotContain("example-test-password", saved.DocumentElement.OuterHtml);
        await Submit(saved, "/settings/email", "remove-email", []);
        Assert.False(mail.IsSet());
    }

    [Fact]
    public async Task JobsOfferActionsForDraftsAndBlockedDeployments()
    {
        var jobs = host.Services.GetRequiredService<JobStore>();
        jobs.Upload("Draft", "Console.WriteLine(42);");
        var blocked = jobs.Upload("Digest", """
            var job = await Verk.Client.Job.StartAsync();
            Console.WriteLine(job.Variable("region"));
            """);
        Assert.True(jobs.Deploy(blocked.JobId, blocked.Id));

        var page = await Get("/jobs");
        Assert.Equal("jobs/Draft", Link(page, "Review draft for Draft"));
        var settings = await Get(Link(page, "Fix settings for Digest"));
        Assert.Equal("variables?name=region", Link(settings, "Set variable region"));
        Assert.Empty(page.QuerySelectorAll("button[name=JobId]"));

        host.Services.GetRequiredService<VariableStore>().Set("region", "SE");
        var updated = await Get("/jobs");
        Assert.Equal("Digest", Assert.Single(updated.QuerySelectorAll("button[name=JobId]")).GetAttribute("value"));
    }

    [Fact]
    public async Task RunHistoryShowsLogsImmediatelyAndKeepsTheIssueFilterWhenChangingDates()
    {
        var jobs = host.Services.GetRequiredService<JobStore>();
        var runs = host.Services.GetRequiredService<RunStore>();
        var job = jobs.Upload("Inventory", "Console.WriteLine(42);");
        var failed = runs.Create(job, RunTrigger.Test).Start().Finish(RunStatus.Failed);
        var passed = runs.Create(job, RunTrigger.Test).Start().Finish(RunStatus.Succeeded);
        var twoDaysAgo = failed.QueuedAt.AddDays(-2);
        runs.Save(failed with { QueuedAt = twoDaysAgo });
        runs.Save(passed with { QueuedAt = twoDaysAgo });

        var history = await Get("/runs");
        Assert.NotNull(history.QuerySelector($"table a[href='runs/{passed.Id}']"));
        var issues = await Get(Link(history, "Issues"));
        var chartLink = Assert.Single(issues.QuerySelectorAll("a[href*='&at=']"));
        var selected = await Get(chartLink.GetAttribute("href")!);
        Assert.Equal($"runs/{failed.Id}", Assert.Single(selected.QuerySelectorAll("table a")).GetAttribute("href"));
        var empty = await Get(Link(selected, "24 hours"));
        var all = await Get(Link(empty, "See all dates"));
        Assert.Equal($"runs/{failed.Id}", Assert.Single(all.QuerySelectorAll("table a")).GetAttribute("href"));
    }

    private void PublishWeather()
    {
        var jobs = host.Services.GetRequiredService<JobStore>();
        var runs = host.Services.GetRequiredService<RunStore>();
        var widget = jobs.Upload("Weather", """
            var job = await Verk.Client.Job.StartAsync();
            await job.Widget("Local weather", await Widget.RenderAsync(job.Variable("conditions"))).PublishAsync();
            """, new() { ["Widget.razor"] = "<p>@Model</p> @code { [Parameter] public string? Model { get; set; } }" });
        Assert.True(jobs.Deploy(widget.JobId, widget.Id));
        string[] conditions = ["Cloudy", "Rain", "Sunny"];
        var editions = conditions.Select(_ => runs.Create(widget, RunTrigger.Manual)).OrderBy(run => run.Id);
        foreach (var (run, weather) in editions.Zip(conditions))
        {
            var report = JsonSerializer.Serialize(new
            {
                title = "Local weather", blocks = Array.Empty<object>(), widget = new { html = $"<p>{weather}</p>" },
            });
            runs.SaveCompleted(run.Start().Finish(RunStatus.Succeeded), null, null, report, requireWidget: true);
        }
    }

    private static string Link(IDocument page, string label, string scope = "") =>
        Assert.Single(page.QuerySelectorAll($"{scope} a"), link => link.TextContent.Trim() == label).GetAttribute("href")!;

    private async Task<IDocument> Get(string path) => new HtmlParser().ParseDocument(await browser.GetStringAsync(path));

    private async Task<IDocument> Submit(IDocument page, string path, string handler, Dictionary<string, string> fields)
    {
        var form = page.QuerySelector($"input[name=_handler][value='{handler}']")!.Closest("form")!;
        foreach (var input in form.QuerySelectorAll("input[type=hidden]"))
        {
            fields.Add(input.GetAttribute("name")!, input.GetAttribute("value")!);
        }
        using var content = new FormUrlEncodedContent(fields);
        using var response = await browser.PostAsync(path, content);
        Assert.Equal(new Uri(browser.BaseAddress!, path).AbsolutePath, response.RequestMessage!.RequestUri!.AbsolutePath);
        response.EnsureSuccessStatusCode();
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    public async ValueTask DisposeAsync()
    {
        browser.Dispose();
        await host.DisposeAsync();
        root.Delete(recursive: true);
    }
}
