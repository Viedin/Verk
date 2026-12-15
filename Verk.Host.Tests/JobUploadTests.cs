using Verk.Host.Features.Jobs;
using Verk.Host.Features.Runs;
using Microsoft.AspNetCore.Http;

namespace Verk.Host.Tests;

public sealed class JobUploadTests
{
    [Fact]
    public void UpgradingKeepsTestedSourceAndSchedulesIntact()
    {
        const string original = "#:package Kvarn.Client@1.*\n// kvarn: schedule 0 8 * * *\nusing Kvarn.Client;";
        Assert.Equal(original, JobSource.Prepare(original));
        Assert.True(JobSource.UsesLegacyClient(original));
        Assert.Equal("0 8 * * *", JobSource.Schedule(original));

        var updated = JobSource.Prepare("using Verk.Client;");
        Assert.Equal("#:package Verk.Client@1.*\n\nusing Verk.Client;", updated);
        Assert.False(JobSource.UsesLegacyClient(updated));
    }

    [Theory]
    [InlineData("\uFEFF", "\n")]
    [InlineData("", "\r")]
    [InlineData("", "\r\n")]
    public async Task ValidateScheduleAndAppAfterNormalizing(string prefix, string newline)
    {
        await using var host = new TestHost();
        var request = new DefaultHttpContext().Request;
        var source = $"{prefix}// verk: schedule broken{newline}Run();";
        Assert.NotNull((await JobSource.ReadAsync(source, null)).Problem);
        Assert.Equal(400, Assert.Throws<ApiProblem>(() => host.Actions.Test("Test", new(source), request)).Status);
        var valid = source.Replace("broken", "0 9 * * *");
        Assert.Equal(400, Assert.Throws<ApiProblem>(() =>
            host.Actions.Test("Test", new(valid, new() { ["Home.razor"] = "Home" }), request)).Status);
        Assert.False(host.Jobs.Exists("Test"));
        host.Actions.Test("Test", new(valid), request);
        var draft = host.Jobs.Find("Test")!.Draft!;
        Assert.Equal("0 9 * * *", draft.Schedule);
        Assert.Equal((await JobSource.ReadAsync(valid, null)).Source, draft.Source);
    }

    [Fact]
    public async Task InvalidStoredScheduleDoesNotBreakListingOrBlockNextJob()
    {
        await using var host = new TestHost();
        var bad = host.Jobs.Upload("A", "// verk: schedule broken\nRun();");
        var good = host.Jobs.Upload("B", "// verk: schedule * * * * *\nRun();");
        Assert.True(host.Jobs.Deploy("A", bad.Id));
        Assert.True(host.Jobs.Deploy("B", good.Id));
        var jobs = host.Actions.List(new DefaultHttpContext().Request);
        Assert.Null(jobs[0].NextRunAt);
        Assert.NotNull(jobs[1].NextRunAt);
        host.Scheduler.Tick(DateTimeOffset.UtcNow.AddMinutes(2));
        var run = Assert.Single(host.Runs.List(10));
        Assert.Equal("B", run.JobId);
        Assert.Equal(RunTrigger.Schedule, run.Trigger);
    }

    [Fact]
    public async Task StaleEditorCannotOverwriteDraftWithSameVersionNumber()
    {
        await using var host = new TestHost();
        var request = new DefaultHttpContext().Request;
        host.Actions.Test("Editor", new("Original();"), request);
        var first = host.Actions.GetSource("Editor", "latest");
        var second = host.Actions.GetSource("Editor", "latest");
        Assert.NotNull(first.Revision);
        host.Actions.Test("Editor", new("Changed();", ExpectedRevision: first.Revision), request);
        var changed = host.Actions.GetSource("Editor", "latest");
        Assert.Equal(first.Version, changed.Version);
        Assert.NotEqual(first.Revision, changed.Revision);
        var conflict = Assert.Throws<ApiProblem>(() =>
            host.Actions.Test("Editor", new("Other();", ExpectedRevision: second.Revision), request));
        Assert.Equal(409, conflict.Status);
        Assert.Equal(changed, host.Actions.GetSource("Editor", "latest"));
        Assert.Equal(2, host.Runs.List(10).Count);
        host.Actions.Test("Editor", new("Merged();", ExpectedRevision: changed.Revision), request);
        Assert.Contains("Merged();", host.Actions.GetSource("Editor", "latest").Source);
    }

    [Fact]
    public async Task PreparedSourceAtLimitRoundTripsWithoutGrowing()
    {
        await using var host = new TestHost();
        var request = new DefaultHttpContext().Request;
        var source = "\uFEFFRun();\r\n" + new string(' ', JobSource.MaxLength - "Run();\n".Length);
        host.Actions.Test("Long", new(source), request);
        var draft = host.Actions.GetSource("Long", "draft");
        Assert.Equal(draft.Source, (await JobSource.ReadAsync(draft.Source, null)).Source);
        using var buffer = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("\uFEFF" + draft.Source.ReplaceLineEndings("\r\n")));
        var upload = new FormFile(buffer, 0, buffer.Length, "File", "Long.cs");
        Assert.Equal(draft.Source, (await JobSource.ReadAsync(null, upload)).Source);
        host.Actions.Test("Long", new(draft.Source), request);
        Assert.Equal(draft.Revision, host.Actions.GetSource("Long", "latest").Revision);
        Assert.Equal(400, Assert.Throws<ApiProblem>(() => host.Actions.Test("Long", new(source + "a"), request)).Status);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("New")]
    public async Task CreationAndManagementLinksAreDistinct(string name)
    {
        await using var host = new TestHost();
        Assert.True(host.Jobs.TryCreateJob(name, "Run();"));
        Assert.Equal($"jobs/{name}/manage", Assert.Single(host.Jobs.List()).ManageUrl);
        Assert.EndsWith($"/jobs/{name}/manage", Assert.Single(host.Actions.List(new DefaultHttpContext().Request)).Url);
    }
}
