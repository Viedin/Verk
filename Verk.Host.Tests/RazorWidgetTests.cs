using Verk.Api;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Reports;
using Verk.Host.Features.Runs;
using Microsoft.AspNetCore.Http;

namespace Verk.Host.Tests;

public sealed class RazorWidgetTests
{
    private const string Source = "// verk: schedule 0 8 * * *\nRun();";
    private const string Report = """{"title":"Orders","blocks":[],"widget":{"html":"<strong>64</strong>"}}""";

    private static JobSourceRequest Widget(string page = "<strong>64</strong>") =>
        new(Source, new() { ["Widget.razor"] = page });

    [Fact]
    public async Task BothFilesMustMatchTheSuccessfulTest()
    {
        await using var host = new TestHost();
        var request = new DefaultHttpContext().Request;
        var test = host.Actions.Test("Orders", Widget(), request);
        var draft = host.Jobs.Find("Orders")!.Draft!;
        Assert.True(draft.IsWidget);
        Assert.False(draft.IsApp);
        Assert.Equal("0 8 * * *", draft.Schedule);
        Assert.Null(draft.PagesJson);
        Assert.False(draft.Matches(Source, null));

        host.Runs.SaveCompleted(host.Runs.Find(test.Id)!.Start().Finish(RunStatus.Succeeded), null, null, Report);
        Assert.Empty(host.Reports.Latest());
        await Assert.ThrowsAsync<ApiProblem>(() => host.Actions.DeployAsync("Orders", Widget("Changed"), request));
        await Assert.ThrowsAsync<ApiProblem>(() => host.Actions.DeployAsync("Orders", Widget() with { Source = "Other();" }, request));
        var deployment = await host.Actions.DeployAsync("Orders", Widget(), request);
        Assert.Null(deployment.AppUrl);
        Assert.False(host.Jobs.Find("Orders")!.Deployed!.AppEnabled);
        Assert.Empty(host.Dashboard.DeployedApps());
        var listed = Assert.Single(host.Actions.List(request));
        Assert.True(listed.IsWidget);
        Assert.False(listed.IsApp);
        Assert.NotNull(listed.NextRunAt);
        Assert.Null(listed.AppStatus);
        Assert.Equal("Manual", host.Actions.Run("Orders", request).Trigger);
    }

    [Fact]
    public async Task WidgetStagesProjectSourcesWithoutAppHosting()
    {
        await using var host = new TestHost();
        var version = host.Jobs.Upload("Orders", "#:package Example@1.2.3\nRun();", Widget("\uFEFF<p>Hi</p>\r\n").Pages);
        using var workspace = RunWorkspace.Create(host.WorkPath, version.Id);
        workspace.Stage(version, []);
        Assert.True(workspace.UsesProject);
        var project = Path.Combine(workspace.Work, "app");
        Assert.Equal("<p>Hi</p>\n", File.ReadAllText(Path.Combine(project, "Widget.razor")));
        Assert.Contains("Example", File.ReadAllText(Path.Combine(project, "VerkApp.csproj")));
        Assert.DoesNotContain("#:package", File.ReadAllText(Path.Combine(project, "Run.cs")));
        Assert.True(File.Exists(Path.Combine(project, "Widget.razor.cs")));
        Assert.False(File.Exists(Path.Combine(project, "FrameHosting.cs")));
        Assert.False(File.Exists(Path.Combine(project, "App.razor")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"title":"Missing widget","blocks":[{"kind":"metric","title":"Count","text":"1"}]}""")]
    public async Task MissingSnapshotFailsWithoutReplacingTheLastGoodEditionOrState(string? badReport)
    {
        await using var host = new TestHost();
        var version = host.Jobs.Upload("Orders", Source, Widget().Pages);
        Assert.True(host.Jobs.Deploy(version.JobId, version.Id));
        var first = host.QueueInOrder(version, RunTrigger.Schedule, 1);
        host.Runs.SaveCompleted(first.Start().Finish(RunStatus.Succeeded), null, "1", Report);
        var next = host.QueueInOrder(version, RunTrigger.Schedule, 2);
        host.Workers.Create = (_, workspace) =>
        {
            File.WriteAllText(Path.Combine(workspace.Output, "state.json"), "2");
            if (badReport is not null)
            {
                File.WriteAllText(Path.Combine(workspace.Output, "report.json"), badReport);
            }
            var worker = new TestWorker();
            worker.Complete(0);
            return worker;
        };

        await host.Executor.ExecuteAsync(next.Id, CancellationToken.None);
        var failure = host.Runs.Find(next.Id)!;
        Assert.Equal(RunStatus.Failed, failure.Status);
        Assert.Contains("Publish a widget", failure.Error);
        Assert.Equal("1", host.Jobs.FindState(version.JobId)?.Value);
        var catalog = new LibraryCatalog(host.Jobs, host.Apps, host.Reports);
        var tile = Assert.Single(catalog.Load(true).Widgets);
        Assert.True(tile.RefreshFailed);
        Assert.Equal("<strong>64</strong>", tile.Preview?.Widget?.Html);
    }

    [Fact]
    public async Task DeskEligibilityFollowsDeployedTypeEvenWithOldJobReportsAndPins()
    {
        await using var host = new TestHost();
        var browser = new DefaultHttpContext();
        var dashboard = host.Dashboard;
        var job = host.Jobs.Upload("Orders", "Run();");
        Assert.True(host.Jobs.Deploy(job.JobId, job.Id));
        var run = host.Runs.Create(job, RunTrigger.Manual);
        host.Runs.SaveCompleted(run.Start().Finish(RunStatus.Succeeded), null, null, Report);

        var widget = host.Jobs.Upload("Orders", Source, Widget().Pages);
        dashboard.SetPinned(browser, "Orders", true);
        Assert.False(dashboard.CanPinWidget("Orders"));
        Assert.Empty(dashboard.Pins(browser));
        Assert.Empty(dashboard.DeployedWidgets());
        Assert.False(browser.Response.Headers.ContainsKey("Set-Cookie"));

        Assert.True(host.Jobs.Deploy(widget.JobId, widget.Id));
        Assert.True(dashboard.CanPinWidget("Orders"));
        dashboard.SetPinned(browser, "Orders", true);
        Assert.Equal("Orders", Assert.Single(dashboard.Pins(browser)));
        Assert.Empty(host.Reports.Latest(widgetsOnly: true));
        Assert.Null(Assert.Single(new LibraryCatalog(host.Jobs, host.Apps, host.Reports).Load(true).Widgets).Preview);
        Assert.True(host.Reports.Exists("Orders"));

        var app = host.TestedApp("Counter");
        Assert.True(host.Jobs.Deploy(app.JobId, app.Id));
        dashboard.SetPinned(browser, app.JobId, true);
        var replacement = host.Jobs.Upload("Orders", "RunAgain();");
        Assert.True(dashboard.CanPinWidget("Orders"));
        Assert.True(host.Jobs.Deploy(replacement.JobId, replacement.Id));
        Assert.False(dashboard.CanPinWidget("Orders"));
        Assert.Equal("Counter", Assert.Single(dashboard.Layout(browser)).JobId);
        Assert.True(dashboard.SaveLayout(browser, [new("Counter", 6, 2)]));
        Assert.False(dashboard.SaveLayout(browser, [new("Counter"), new("Orders")]));
    }

    [Fact]
    public void OnlyAStandaloneWidgetCanHaveAScheduleAlongsideRazor()
    {
        Assert.Null(JobPages.Problem(Source, Widget().Pages));
        Assert.NotNull(JobPages.Problem(Source, Widget(" ").Pages));
        Assert.NotNull(JobPages.Problem(Source, Widget(new string('x', JobSourceRequest.MaxPageBytes + 1)).Pages));
        Assert.NotNull(JobPages.Problem("Run();", new Dictionary<string, string> { ["../Widget.razor"] = "Bad" }));
        var app = Widget().Pages!;
        app["Home.razor"] = "Home";
        Assert.Null(JobPages.Problem("Run();", app));
        Assert.NotNull(JobPages.Problem(Source, app));
    }
}
