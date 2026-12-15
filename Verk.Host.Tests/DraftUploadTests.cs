namespace Verk.Host.Tests;

public sealed class DraftUploadTests
{
    [Fact]
    public async Task NewJobCreatesASingleFileDraftOnlyOnce()
    {
        await using var host = new TestHost();

        Assert.True(host.Jobs.TryCreateJob("Counter", "Start();"));
        Assert.False(host.Jobs.TryCreateJob("Counter", "Restart();"));

        var job = host.Jobs.Find("Counter")!;
        Assert.Null(job.Deployed);
        Assert.NotNull(job.Draft);
        Assert.True(job.Draft.Matches("Start();", null));
        Assert.Equal(1, job.Draft.Number);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task NewJobCannotReplaceAnAppOrDeployedJob(bool isApp, bool deployed)
    {
        await using var host = new TestHost();
        var original = isApp ? host.TestedApp("Counter") : host.Jobs.Upload("Counter", "Start();");
        if (deployed)
        {
            Assert.True(host.Jobs.Deploy("Counter", original.Id));
        }

        Assert.False(host.Jobs.TryCreateJob("Counter", "Restart();"));
        Assert.Equal(original.Id, host.Jobs.Find("Counter")!.Latest.Id);
    }
}
