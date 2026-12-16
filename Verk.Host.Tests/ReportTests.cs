using Verk.Host.Features.Jobs;
using Verk.Host.Features.Reports;
using Verk.Host.Features.Runs;
using Microsoft.AspNetCore.Http;

namespace Verk.Host.Tests;

public sealed class ReportTests
{
    private const string Picks = """{"title":"Today","blocks":[{"kind":"list","items":[{"title":"Fredy"}]}]}""";
    private const string Empty = """{"title":"No releases","blocks":[{"kind":"list","items":[]}]}""";

    [Fact]
    public async Task TestRunPreviewsBothOutputsWithoutPublishingEvenAfterDeploy()
    {
        await using var host = new TestHost();
        var version = host.Jobs.Upload("Picks", "Run();");
        var request = new DefaultHttpContext().Request;
        var run = host.Runs.Create(version, RunTrigger.Test);
        host.Workers.Create = (_, workspace) =>
        {
            File.WriteAllText(Path.Combine(workspace.Output, "result.json"), "42");
            File.WriteAllText(Path.Combine(workspace.Output, "report.json"), Picks);
            var worker = new TestWorker();
            worker.Complete(0);
            return worker;
        };

        Assert.Null(RunsApi.Progress(host.Runs, run.Id, 0, request).Report);
        await host.Executor.ExecuteAsync(run.Id, CancellationToken.None);
        var progress = RunsApi.Progress(host.Runs, run.Id, 0, request);
        Assert.Equal("42", progress.Result);
        Assert.Equal(Picks, progress.Report);
        Assert.True(host.Runs.PassedTest(version.Id));
        Assert.True(host.Jobs.Deploy(version.JobId, version.Id));
        Assert.False(host.Reports.Exists(version.JobId));
        Assert.Null(host.Reports.Edition(version.JobId, run.Id));

        var manual = host.Runs.Create(version, RunTrigger.Manual);
        await host.Executor.ExecuteAsync(manual.Id, CancellationToken.None);
        Assert.Equal(manual.Id, Assert.Single(host.Reports.Latest()).Run.Id);
        Assert.True(host.Reports.Edition(version.JobId, manual.Id)!.HasResult);
        Assert.Equal("Today", host.Reports.Previews([manual.Id])[manual.Id].Title);
    }

    [Fact]
    public async Task HistorySkipsFailuresAndTestsButPublishesAnEmptyEdition()
    {
        await using var host = new TestHost();
        var job = Deploy(host);
        var first = host.QueueInOrder(job, RunTrigger.Manual, 1);
        host.Runs.SaveCompleted(first.Start().Finish(RunStatus.Succeeded), null, null, Picks);
        var failed = host.QueueInOrder(job, RunTrigger.Schedule, 2);
        host.Runs.SaveCompleted(failed.Start().Finish(RunStatus.Failed), null, null, Empty);
        var test = host.QueueInOrder(job, RunTrigger.Test, 3);
        host.Runs.SaveCompleted(test.Start().Finish(RunStatus.Succeeded), null, null, Empty);

        var stale = Assert.Single(host.Reports.Latest(job.JobId));
        Assert.Equal(first.Id, stale.Run.Id);
        Assert.Equal(failed.Id, stale.NewerRun?.Id);
        Assert.Null(host.Reports.Edition(job.JobId, failed.Id));
        Assert.Null(host.Reports.Edition("Other", first.Id));

        var last = host.QueueInOrder(job, RunTrigger.Schedule, 4);
        host.Runs.SaveCompleted(last.Start().Finish(RunStatus.Succeeded), null, null, Empty);
        var current = Assert.Single(host.Reports.Latest());
        Assert.Equal(last.Id, current.Run.Id);
        Assert.Equal("No releases", current.Title);
        Assert.Null(current.NewerRun);
        var edition = host.Reports.Edition(job.JobId, last.Id)!;
        Assert.False(edition.HasResult);
        Assert.Empty(Assert.Single(edition.Document.Blocks).Items!);
        Assert.Equal(first.Id, edition.PreviousId);
        Assert.Null(edition.NextId);
        Assert.Equal(last.Id, host.Reports.Edition(job.JobId, first.Id)?.NextId);

        var silent = host.QueueInOrder(job, RunTrigger.Manual, 5);
        host.Runs.SaveCompleted(silent.Start().Finish(RunStatus.Succeeded), null, null);
        Assert.Equal(silent.Id, Assert.Single(host.Reports.Latest()).NewerRun?.Id);
        Assert.Null(host.Reports.Edition(job.JobId, silent.Id));
    }

    [Fact]
    public async Task AppShortcutsFollowTheDeploymentWhenAnAppBecomesAJob()
    {
        await using var host = new TestHost();
        var app = host.TestedApp("Counter");
        Assert.Empty(host.Dashboard.DeployedApps());
        Assert.True(host.Jobs.Deploy(app.JobId, app.Id));
        var browser = PinFromNewBrowser(host, app.JobId);
        var draft = host.Jobs.Upload(app.JobId, "Run();");
        Assert.Equal(app.JobId, Assert.Single(host.Dashboard.DeployedApps()));
        Assert.Contains(app.JobId, host.Dashboard.Pins(browser));

        host.Runs.Save(host.Runs.Create(draft, RunTrigger.Test).Start().Finish(RunStatus.Succeeded));
        Assert.True(host.Jobs.Deploy(draft.JobId, draft.Id));
        Assert.Empty(host.Dashboard.DeployedApps());
    }

    [Fact]
    public async Task TheDeployedPagesDetermineWhetherToUseACustomAppWidget()
    {
        await using var host = new TestHost();
        var plain = host.TestedApp("Plain");
        Assert.True(host.Jobs.Deploy(plain.JobId, plain.Id));
        var version = host.Jobs.Upload("Clock", "Run();", new()
        {
            ["Home.razor"] = "@page \"/\"",
            ["Widget.razor"] = "@page \"/widget\"",
        });
        host.Runs.Save(host.Runs.Create(version, RunTrigger.Test).Start().Finish(RunStatus.Succeeded));
        Assert.Empty(host.Dashboard.AppWidgets(["Clock"]));
        Assert.True(host.Jobs.Deploy(version.JobId, version.Id));
        Assert.Empty(host.Dashboard.AppWidgets(["Plain"]));

        var replacement = host.TestedApp("Clock");
        Assert.Equal("Clock", Assert.Single(host.Dashboard.AppWidgets(["Plain", "Clock"])));
        Assert.True(host.Jobs.Deploy(replacement.JobId, replacement.Id));
        Assert.Empty(host.Dashboard.AppWidgets(["Clock"]));
    }

    [Fact]
    public async Task CopyingADeskKeepsItsLayoutAndEditsOnlyAffectTheCopy()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var browser = PinApps(host, "Counter", "Notes");
        DashboardTile[] original = [new("Notes", 4, 2, Column: 3, Row: 2), new("Counter", 6, 3)];
        Assert.True(dashboard.SaveLayout(browser, original));

        var copy = dashboard.SaveDesk(browser, " Focus ", null, DashboardDesk.Home);
        Assert.Equal("Focus", copy.Name);
        Assert.Equal(original, dashboard.Layout(browser, copy.Id));
        dashboard.Swap(browser, "Counter", "Notes", copy.Id);
        Assert.Equal(["Counter", "Notes"], dashboard.Order(browser, copy.Id));
        dashboard.SetPinned(browser, "Counter", false, copy.Id);
        Assert.True(dashboard.SaveLayout(browser, [new("Notes", 12, 1)], copy.Id));
        Assert.Equal(new DashboardTile("Notes", 12, 1), Assert.Single(dashboard.Layout(browser, copy.Id)));
        Assert.Equal(original, dashboard.Layout(browser));
    }

    [Fact]
    public async Task DeskNamesAndPinsAreScopedToTheBrowser()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var first = PinApps(host, "Clock");
        var desk = dashboard.SaveDesk(first, "Work", null, DashboardDesk.Home);
        var other = new DefaultHttpContext();
        var blank = dashboard.SaveDesk(other, "Work", null, null);
        Assert.Empty(dashboard.Layout(other, blank.Id));
        Assert.Equal(DashboardDesk.Home, dashboard.OpenDesk(other, desk.Id).Id);
        dashboard.SetPinned(other, "Clock", true, desk.Id);
        Assert.Empty(dashboard.Layout(other, desk.Id));
        Assert.Throws<ApiProblem>(() => dashboard.SaveDesk(other, "Copy", null, desk.Id));
        Assert.Throws<ApiProblem>(() => dashboard.SaveDesk(other, "Changed", desk.Id, null));
        Assert.Throws<ApiProblem>(() => dashboard.SaveDesk(other, " work ", null, null));
        Assert.Throws<ApiProblem>(() => dashboard.SaveDesk(other, "  ", null, null));
        Assert.Throws<ApiProblem>(() => dashboard.SaveDesk(other, new string('a', 33), null, null));
        Assert.Equal(["My desk", "Work"], dashboard.Desks(other).Select(d => d.Name));
        Assert.Equal("Work", dashboard.OpenDesk(first, desk.Id).Name);
        Assert.Equal("Clock", Assert.Single(dashboard.Pins(first)));
    }

    [Fact]
    public async Task DashboardPinsBelongToOneBrowserAndDisappearOnWidgetDeletion()
    {
        await using var host = new TestHost();
        var job = DeployWidget(host);
        const string snapshot = """{"title":"Today","blocks":[],"widget":{"html":"<p>Today</p>"}}""";
        var run = host.Runs.Create(job, RunTrigger.Manual);
        host.Runs.SaveCompleted(run.Start().Finish(RunStatus.Succeeded), null, null, snapshot, requireWidget: true);
        var first = PinFromNewBrowser(host, job.JobId);
        var other = PinFromNewBrowser(host, job.JobId);
        host.Dashboard.SetPinned(first, job.JobId, true);
        Assert.Equal(job.JobId, Assert.Single(host.Dashboard.Pins(first)));
        host.Dashboard.SetPinned(first, job.JobId, false);
        Assert.Empty(host.Dashboard.Pins(first));
        Assert.Contains(job.JobId, host.Dashboard.Pins(other));

        host.Jobs.Delete(job.JobId);
        Deploy(host);
        Assert.Empty(host.Dashboard.Pins(other));
        Assert.Empty(host.Reports.JobIds());
        Assert.Null(host.Reports.Edition(job.JobId, run.Id));
        Assert.Equal(snapshot, host.Runs.ReadReport(run.Id));
    }

    [Fact]
    public async Task DashboardOrdersAppAndWidgetPinsTogetherAndSwapsOnlyThisBrowsersPins()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var report = DeployWidget(host);
        var app = host.TestedApp("Counter");
        Assert.True(host.Jobs.Deploy(app.JobId, app.Id));
        var first = new DefaultHttpContext();
        Assert.Empty(dashboard.Order(first));
        dashboard.Swap(first, report.JobId, app.JobId);
        Assert.False(first.Response.Headers.ContainsKey("Set-Cookie"));

        dashboard.SetPinned(first, report.JobId, true);
        dashboard.SetPinned(first, app.JobId, true);
        var next = NextRequest(first);
        var other = PinFromNewBrowser(host, report.JobId);
        dashboard.Swap(other, report.JobId, app.JobId);
        Assert.Equal(report.JobId, Assert.Single(dashboard.Order(other)));
        dashboard.SetPinned(other, app.JobId, true);

        Assert.Equal([report.JobId, app.JobId], dashboard.Order(next));
        dashboard.Swap(next, report.JobId, app.JobId);
        dashboard.Swap(next, app.JobId, app.JobId);
        dashboard.Swap(next, report.JobId, "missing");
        Assert.Equal([app.JobId, report.JobId], dashboard.Order(NextRequest(first)));
        Assert.Equal([report.JobId, app.JobId], dashboard.Order(other));
    }

    [Fact]
    public async Task DashboardAppendsRepinnedItemsAfterTheLastPositionWithoutDuplicates()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var browser = PinApps(host, "Counter", "Notes", "Weather");

        dashboard.SetPinned(browser, "Counter", false);
        dashboard.SetPinned(browser, "Counter", true);
        dashboard.SetPinned(browser, "Weather", true);
        Assert.Equal(["Notes", "Weather", "Counter"], dashboard.Order(browser));
        dashboard.Swap(browser, "Notes", "Counter");
        Assert.Equal(["Counter", "Weather", "Notes"], dashboard.Order(browser));
        host.Jobs.Delete("Weather");
        Assert.Equal(["Counter", "Notes"], dashboard.Order(browser));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 1)]
    [InlineData(150, 1)]
    [InlineData(201, 1)]
    [InlineData(202, 2)]
    [InlineData(274, 2)]
    [InlineData(346, 3)]
    [InlineData(418, 3)]
    [InlineData(1000, 7)]
    [InlineData(2000, 7)]
    public void RequestedWidgetHeightSnapsToTheNearestGridRow(int pixels, int expectedRows) =>
        Assert.Equal(expectedRows, DashboardTile.RowsFor(pixels));

    [Fact]
    public async Task DashboardLayoutPersistsPerBrowserAndKeepsSizesWithTilesWhenSwapping()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var first = new DefaultHttpContext();
        var other = new DefaultHttpContext();
        Assert.Empty(dashboard.Layout(first));
        foreach (var name in new[] { "Counter", "Notes" })
        {
            var app = host.TestedApp(name);
            Assert.True(host.Jobs.Deploy(app.JobId, app.Id));
            dashboard.SetPinned(first, name, true);
            dashboard.SetPinned(other, name, true);
        }

        DashboardTile[] initial = [new("Counter"), new("Notes")];
        DashboardTile[] resized = [new("Notes", 4, 1), new("Counter", 8, 7)];
        Assert.Equal(initial, dashboard.Layout(first));
        Assert.True(dashboard.SaveLayout(first, resized));
        var next = NextRequest(first);
        Assert.Equal(resized, dashboard.Layout(next));
        Assert.Equal(["Notes", "Counter"], dashboard.Order(next));
        Assert.Equal(initial, dashboard.Layout(other));

        dashboard.Swap(next, "Notes", "Counter");
        Assert.Equal([resized[1], resized[0]], dashboard.Layout(next));
        DashboardTile[] adjusted = [new("Counter", 12), new("Notes", 6, 2)];
        Assert.True(dashboard.SaveLayout(next, adjusted));
        Assert.Equal(adjusted, dashboard.Layout(next));
        Assert.True(dashboard.SaveLayout(next, initial));
        Assert.Equal(initial, dashboard.Layout(next));
    }

    [Fact]
    public async Task DashboardPersistsGapsAndSubmissionOrderAlongsideAutomaticPins()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var browser = PinApps(host, "Counter", "Notes", "Weather");
        var other = PinFromNewBrowser(host, "Counter");
        DashboardTile[] placed =
        [
            new("Weather", 3, 1, Column: 10, Row: DashboardTile.MaxRow),
            new("Notes"),
            new("Counter", 4, 2, Column: 3, Row: 4),
        ];

        Assert.True(dashboard.SaveLayout(browser, placed));
        var next = NextRequest(browser);
        Assert.Equal(placed, dashboard.Layout(next));
        Assert.Equal(["Weather", "Notes", "Counter"], dashboard.Order(next));
        Assert.Equal(new DashboardTile("Counter"), Assert.Single(dashboard.Layout(other)));

        dashboard.Swap(next, "Weather", "Counter");
        DashboardTile[] automatic = [new("Counter", 4, 2), new("Notes"), new("Weather", 3, 1)];
        Assert.Equal(automatic, dashboard.Layout(next));
    }

    [Fact]
    public async Task DashboardSwapExchangesEqualSizedPlacementsAndLeavesOtherTilesAlone()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var browser = PinApps(host, "Counter", "Notes", "Weather");
        var left = new DashboardTile("Counter", 6, 2, Column: 1, Row: 1);
        var right = new DashboardTile("Notes", 6, 2, Column: 7, Row: 2);
        var bottom = new DashboardTile("Weather", 6, 1, Column: 1, Row: 3);
        Assert.True(dashboard.SaveLayout(browser, [left, right, bottom]));

        dashboard.Swap(browser, "Counter", "Notes");
        Assert.Equal([left with { JobId = "Notes" }, right with { JobId = "Counter" }, bottom],
            dashboard.Layout(browser));
    }

    [Fact]
    public async Task DashboardRejectsPartialCoordinatesOutOfBoundsAndOverlappingTilesAtomically()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var browser = PinApps(host, "Counter", "Notes");
        var first = new DashboardTile("Notes", 4, 3, Column: 2, Row: 2);
        var second = new DashboardTile("Counter", Column: 5, Row: 5);
        Assert.True(dashboard.SaveLayout(browser, [first, second]));

        DashboardTile[] invalid =
        [
            first with { Column = 0 }, first with { Row = 0 },
            first with { Column = -1 }, first with { Row = -1 },
            first with { Column = int.MaxValue }, first with { Row = DashboardTile.MaxRow + 1 },
            first with { Column = 10 }, first with { Width = 0, Column = 8 },
            first with { Row = 3 }, first with { Column = 10, Row = 5, Width = 3 },
        ];
        foreach (var tile in invalid)
        {
            Assert.False(dashboard.SaveLayout(browser, [second, tile]));
            Assert.Equal([first, second], dashboard.Layout(browser));
        }

        var replacement = first with { Row = 3 };
        Assert.True(dashboard.SaveLayout(browser, [replacement, second with { Removed = true }]));
        Assert.Equal(replacement, Assert.Single(dashboard.Layout(browser)));
    }

    [Fact]
    public async Task DashboardCanUnpinOneOrAllTilesInTheSameSaveAsLayoutChanges()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var browser = PinApps(host, "Counter", "Notes", "Weather");
        var other = PinFromNewBrowser(host, "Notes");
        var original = dashboard.Layout(browser);
        var removeNotes = new DashboardTile("Notes", Removed: true);
        Assert.False(dashboard.SaveLayout(browser, [removeNotes, new("Counter"), new("Notes")]));
        Assert.False(dashboard.SaveLayout(browser, [removeNotes, new("Counter"), new("Weather", 99)]));
        Assert.Equal(original, dashboard.Layout(browser));

        var weather = new DashboardTile("Weather", 8, 3);
        var counter = new DashboardTile("Counter", 4, 2);
        Assert.True(dashboard.SaveLayout(browser, [weather, removeNotes, counter]));
        Assert.Equal([weather, counter], dashboard.Layout(browser));
        Assert.False(dashboard.SaveLayout(browser, original));
        Assert.True(dashboard.SaveLayout(browser, [weather with { Removed = true }, counter with { Removed = true }]));
        Assert.Empty(dashboard.Pins(browser));
        Assert.Equal("Notes", Assert.Single(dashboard.Pins(other)));
    }

    [Fact]
    public async Task DashboardRejectsPartialStaleOrMalformedLayoutsWithoutChangingPins()
    {
        await using var host = new TestHost();
        var dashboard = host.Dashboard;
        var browser = PinApps(host, "Counter", "Notes", "Weather");

        var stale = dashboard.Layout(browser);
        dashboard.SetPinned(browser, "Weather", false);
        DashboardTile[] current = [new("Counter", 3, 3), new("Notes", 9, 2)];
        Assert.True(dashboard.SaveLayout(browser, current));
        Assert.False(dashboard.SaveLayout(new DefaultHttpContext(), current));
        Assert.False(dashboard.SaveLayout(browser, null!));
        Assert.False(dashboard.SaveLayout(browser, []));
        Assert.False(dashboard.SaveLayout(browser, stale));
        Assert.False(dashboard.SaveLayout(browser, [new("Notes")]));
        DashboardTile[] invalid =
        [
            null!, new(null!), new(""), new("Invalid key"), new("Weather"), new("Notes"),
            new("Counter", -1), new("Counter", 1), new("Counter", 5), new("Counter", 13),
            new("Counter", 4, -1), new("Counter", 6, 8), new("Counter", 8, 100), new("Counter", 12, 274),
        ];
        foreach (var tile in invalid)
        {
            Assert.False(dashboard.SaveLayout(browser, [new("Notes", 12, 4), tile]));
            Assert.Equal(current, dashboard.Layout(browser));
        }
    }

    [Theory]
    [InlineData(5 * 1024 * 1024 + 1, "larger than 5 MB")]
    [InlineData(7, "JSON is invalid")]
    [InlineData(0, "JSON is invalid")]
    public async Task BadOutputFailsTheRunWithoutAdvancingState(int length, string reason)
    {
        await using var host = new TestHost();
        var job = Deploy(host);
        var run = host.Runs.Create(job, RunTrigger.Schedule);
        host.Workers.Create = (_, workspace) =>
        {
            File.WriteAllText(Path.Combine(workspace.Output, "state.json"), "42");
            File.WriteAllText(Path.Combine(workspace.Output, "report.json"), new string('x', length));
            var worker = new TestWorker();
            worker.Complete(0);
            return worker;
        };

        await host.Executor.ExecuteAsync(run.Id, CancellationToken.None);
        var finished = host.Runs.Find(run.Id)!;
        Assert.Equal(RunStatus.Failed, finished.Status);
        Assert.Contains(reason, finished.Error);
        Assert.Null(host.Jobs.FindState(job.JobId));
        Assert.Null(host.Runs.ReadReport(run.Id));
        Assert.Empty(host.Reports.Latest());
    }

    private static JobVersion DeployWidget(TestHost host)
    {
        var widget = host.Jobs.Upload("Picks", "Run();", new() { ["Widget.razor"] = "<p>Today</p>" });
        Assert.True(host.Jobs.Deploy(widget.JobId, widget.Id));
        return widget;
    }

    private static JobVersion Deploy(TestHost host)
    {
        var job = host.Jobs.Upload("Picks", "Run();");
        host.Runs.Save(host.Runs.Create(job, RunTrigger.Test).Start().Finish(RunStatus.Succeeded));
        Assert.True(host.Jobs.Deploy(job.JobId, job.Id));
        return job;
    }

    private static DefaultHttpContext PinApps(TestHost host, params string[] names)
    {
        var browser = new DefaultHttpContext();
        foreach (var name in names)
        {
            var app = host.TestedApp(name);
            Assert.True(host.Jobs.Deploy(app.JobId, app.Id));
            host.Dashboard.SetPinned(browser, name, true);
        }
        return browser;
    }

    private static DefaultHttpContext PinFromNewBrowser(TestHost host, string jobId)
    {
        var initial = new DefaultHttpContext();
        host.Dashboard.SetPinned(initial, jobId, true);
        return NextRequest(initial);
    }

    private static DefaultHttpContext NextRequest(DefaultHttpContext initial)
    {
        var next = new DefaultHttpContext();
        next.Request.Headers.Cookie = Assert.Single(initial.Response.Headers.SetCookie)!.Split(';')[0];
        return next;
    }
}
