using Verk.Host.Features.Reports;
using Verk.Host.Features.Runs;

namespace Verk.Host.Tests;

public sealed class LibraryCatalogTests
{
    private const string Report = """{"title":"Top picks","blocks":[],"widget":{"html":"<p>Yesterday</p>"}}""";

    [Fact]
    public async Task OnlyRunningAppsOpenDirectlyAndUseTheirDeployedWidget()
    {
        await using var host = new TestHost();
        var catalog = new LibraryCatalog(host.Jobs, host.Apps, host.Reports);
        LibraryItem App() => Assert.Single(catalog.Load(includePreviews: true).Apps);

        var plain = host.TestedApp("Counter");
        var draft = App();
        Assert.Null(draft.App);
        Assert.Equal("apps/Counter/manage", draft.Url);

        await host.Apps.DeployAsync("Counter", plain.Id);
        var widget = host.Jobs.Upload("Counter", plain.Source, new()
        {
            ["Home.razor"] = "@page \"/\"",
            ["Widget.razor"] = "@page \"/widget\"",
        });
        Assert.False(App().HasAppWidget);
        host.Runs.Save(host.Runs.Create(widget, RunTrigger.Test).Start().Finish(RunStatus.Succeeded));
        await host.Apps.DeployAsync("Counter", widget.Id);
        host.TestedApp("Counter");

        var live = App();
        Assert.Equal("Running", live.App?.Status);
        Assert.Equal("apps/Counter", live.Url);
        Assert.Equal("apps/Counter/manage", live.ManageUrl);
        Assert.True(live.HasAppWidget);

        await host.Apps.StopAsync("Counter");
        var stopped = App();
        Assert.Equal("Stopped", stopped.App?.Status);
        Assert.Equal(stopped.ManageUrl, stopped.Url);
        Assert.False(stopped.HasAppWidget);
    }

    [Fact]
    public async Task JobReportsStayOutsideTheLibraryAndRemainReadableAfterChangingType()
    {
        await using var host = new TestHost();
        var catalog = new LibraryCatalog(host.Jobs, host.Apps, host.Reports);
        var job = host.Jobs.Upload("Picks", "Run();");
        Assert.True(host.Jobs.Deploy(job.JobId, job.Id));
        var run = host.QueueInOrder(job, RunTrigger.Manual, 1);
        host.Runs.SaveCompleted(run.Start().Finish(RunStatus.Succeeded), null, null, Report);

        var draft = host.TestedApp("Picks");
        var before = catalog.Load(includePreviews: false);
        Assert.Empty(before.Apps);
        Assert.Empty(before.Widgets);
        Assert.True(host.Reports.Exists("Picks"));

        await host.Apps.DeployAsync("Picks", draft.Id);
        var after = catalog.Load(includePreviews: true);
        Assert.Equal("apps/Picks/manage", Assert.Single(after.Apps).ManageUrl);
        Assert.Empty(after.Widgets);
        Assert.NotNull(host.Reports.Edition("Picks", run.Id));
    }

    [Fact]
    public async Task WidgetsAppearBeforePublishingAndKeepTheirLastGoodPreviewOnFailure()
    {
        await using var host = new TestHost();
        var catalog = new LibraryCatalog(host.Jobs, host.Apps, host.Reports);
        var job = host.Jobs.Upload("Picks", "Run();", new() { ["Widget.razor"] = "<p>Today</p>" });
        var draft = Assert.Single(catalog.Load(true).Widgets);
        Assert.Null(draft.Job.Deployed);
        Assert.Empty(host.Dashboard.DeployedWidgets());
        var test = host.QueueInOrder(job, RunTrigger.Test, 1);
        host.Runs.SaveCompleted(test.Start().Finish(RunStatus.Succeeded), null, null, Report);
        Assert.True(host.Jobs.Deploy(job.JobId, job.Id));
        var before = catalog.Load(includePreviews: true);
        Assert.Empty(before.Apps);
        var pending = Assert.Single(before.Widgets);
        Assert.Null(pending.Report);
        Assert.Equal(pending.ManageUrl, pending.Url);
        Assert.Equal("Picks", Assert.Single(host.Dashboard.DeployedWidgets()));

        var published = host.QueueInOrder(job, RunTrigger.Manual, 2);
        host.Runs.SaveCompleted(published.Start().Finish(RunStatus.Succeeded), null, null, Report);
        var failed = host.QueueInOrder(job, RunTrigger.Schedule, 3);
        host.Runs.Save(failed.Start().Finish(RunStatus.Failed));

        var grid = Assert.Single(catalog.Load(includePreviews: true).Widgets);
        Assert.Equal("Top picks", grid.Title);
        Assert.Equal("reports/Picks", grid.Url);
        Assert.Equal("jobs/Picks", grid.ManageUrl);
        Assert.Equal("<p>Yesterday</p>", grid.Preview?.Widget?.Html);
        Assert.True(grid.RefreshFailed);

        var list = Assert.Single(catalog.Load(includePreviews: false).Widgets);
        Assert.Null(list.Preview);
        Assert.Equal(grid.Title, list.Title);
        Assert.True(list.RefreshFailed);
    }

    [Fact]
    public async Task FirstSnapshotShowsLatestAttemptUntilSuccessfulRetry()
    {
        await using var host = new TestHost();
        var catalog = new LibraryCatalog(host.Jobs, host.Apps, host.Reports);
        LibraryItem Card() => Assert.Single(catalog.Load(true).Widgets);
        var widget = host.Jobs.Upload("News", "Run();", new() { ["Widget.razor"] = "<p/>" });
        Assert.True(host.Jobs.Deploy(widget.JobId, widget.Id));
        host.Runs.Save(host.QueueInOrder(widget, RunTrigger.Test, 1).Start().Finish(RunStatus.Failed));
        Assert.Null(Card().Publication);

        var first = host.QueueInOrder(widget, RunTrigger.Schedule, 2);
        Assert.Equal("First snapshot queued", Card().Publication?.FirstSnapshotStatus);
        host.Runs.Save(first.Start());
        Assert.Equal("Creating first snapshot", Card().Publication?.FirstSnapshotStatus);
        host.Runs.Save(first.Start().Finish(RunStatus.Failed));
        var failed = Card();
        Assert.Equal(first.Id, failed.Publication?.LastRun.Id);
        Assert.True(failed.RefreshFailed);
        Assert.Equal("First snapshot failed", failed.Publication?.FirstSnapshotStatus);
        Assert.Null(failed.Preview);

        var retry = host.QueueInOrder(widget, RunTrigger.Manual, 3);
        host.Runs.SaveCompleted(retry.Start().Finish(RunStatus.Succeeded), null, null, Report);
        var ready = Card();
        Assert.False(ready.RefreshFailed);
        Assert.Null(ready.Publication?.FirstSnapshotStatus);
        Assert.Equal(retry.Id, ready.Report?.Run.Id);
    }

    [Fact]
    public async Task WidgetStartsFreshAfterChangingTypeAndKeepsHistoricalLinks()
    {
        await using var host = new TestHost();
        var catalog = new LibraryCatalog(host.Jobs, host.Apps, host.Reports);
        LibraryItem Card() => Assert.Single(catalog.Load(true).Widgets);
        var pages = new Dictionary<string, string> { ["Widget.razor"] = "<p/>" };
        var first = host.Jobs.Upload("News", "First();", pages);
        Assert.True(host.Jobs.Deploy("News", first.Id));
        var a = host.QueueInOrder(first, RunTrigger.Manual, 1);
        host.Runs.SaveCompleted(a.Start().Finish(RunStatus.Succeeded), null, null, Report);
        var update = host.Jobs.Upload("News", "Update();", pages);
        Assert.True(host.Jobs.Deploy("News", update.Id));
        Assert.Equal(a.Id, Card().Report?.Run.Id);

        var job = host.Jobs.Upload("News", "Job();");
        Assert.True(host.Jobs.Deploy("News", job.Id));
        var b = host.QueueInOrder(job, RunTrigger.Schedule, 2);
        host.Runs.SaveCompleted(b.Start().Finish(RunStatus.Succeeded), null, null, Report.Replace("Top picks", "Job report"));
        var latest = host.Jobs.Upload("News", "NewWidget();", pages);
        Assert.True(host.Jobs.Deploy("News", latest.Id));
        var pending = Card();
        Assert.Null(pending.Publication);
        Assert.Null(pending.Preview);
        Assert.Equal(pending.ManageUrl, pending.Url);
        Assert.NotNull(host.Reports.Edition("News", a.Id));
        Assert.NotNull(host.Reports.Edition("News", b.Id));

        var c = host.QueueInOrder(latest, RunTrigger.Schedule, 3);
        host.Runs.SaveCompleted(c.Start().Finish(RunStatus.Succeeded), null, null, Report.Replace("Top picks", "New widget"));
        var current = Card();
        Assert.Equal("reports/News", current.Url);
        Assert.Equal("New widget", current.Preview?.Title);
        Assert.Equal(Assert.Single(host.Reports.Latest("News")).Run.Id, current.Report?.Run.Id);
    }
}
