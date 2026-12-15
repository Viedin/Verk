using Verk.Host.Features.Assistants;
using Verk.Host.Features.Jobs;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol;

namespace Verk.Host.Tests;

public sealed class JobSourceReadTests
{
    [Fact]
    public async Task McpReadsDeployedFilesEvenWhenTheDraftChangesKind()
    {
        await using var host = new TestHost();
        var tools = new VerkTools(host.Actions, new JobGuide(), host.Runs, host.Apps, new HttpContextAccessor());
        var app = host.Jobs.Upload("Tracker", "Start();", new()
        {
            ["Home.razor"] = "@page \"/\"",
            ["Widget.razor"] = "@page \"/widget\"",
            ["History.razor"] = "<h1>History</h1>",
        });
        Assert.True(host.Jobs.Deploy(app.JobId, app.Id));
        var widget = host.Jobs.Upload("Tracker", "Refresh();", new() { ["Widget.razor"] = "<p>Snapshot</p>" });

        var deployed = tools.GetJobSource("Tracker");
        Assert.Equal("App", deployed.Kind);
        Assert.True(deployed.IsDeployed);
        Assert.Equal(app.Number, deployed.Version);
        Assert.Equal(widget.Number, deployed.DraftVersion);
        Assert.True(app.Matches(deployed.Source, deployed.Pages));

        foreach (var selection in new[] { "draft", "latest" })
        {
            var draft = tools.GetJobSource("Tracker", selection);
            Assert.Equal("Widget", draft.Kind);
            Assert.False(draft.IsDeployed);
            Assert.Equal(widget.Number, draft.Version);
            Assert.True(widget.Matches(draft.Source, draft.Pages));
        }

        Assert.Equal(widget.Id, host.Jobs.Find("Tracker")!.Draft!.Id);
        Assert.Empty(host.Runs.List(10));
    }

    [Fact]
    public async Task SourceReadsNeverSilentlySwitchVersions()
    {
        await using var host = new TestHost();
        var tools = new VerkTools(host.Actions, new JobGuide(), host.Runs, host.Apps, new HttpContextAccessor());
        var job = host.Jobs.Upload("Weekly", "Run();");
        Assert.Throws<McpException>(() => tools.GetJobSource("Weekly"));
        Assert.Equal(404, Assert.Throws<ApiProblem>(() => host.Actions.GetSource("Missing")).Status);
        Assert.Equal(400, Assert.Throws<ApiProblem>(() => host.Actions.GetSource("Weekly", "unknown")).Status);
        Assert.Equal(400, Assert.Throws<ApiProblem>(() => host.Actions.GetSource("../Weekly")).Status);

        Assert.True(host.Jobs.Deploy(job.JobId, job.Id));
        Assert.Throws<McpException>(() => tools.GetJobSource("Weekly", "draft"));
        var latest = tools.GetJobSource("Weekly", "latest");
        Assert.Equal("Job", latest.Kind);
        Assert.Null(latest.Pages);
        Assert.Null(latest.DraftVersion);
        Assert.Equal(job.Source, latest.Source);
    }
}
