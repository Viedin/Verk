using Verk.Host.Features.Runs;

namespace Verk.Host.Tests;

public sealed class RunActivityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 15, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("24h", 24, "2026121416")]
    [InlineData("7d", 7, "2026120900")]
    [InlineData("30d", 30, "2026111600")]
    public async Task PeriodsIncludeEmptySlotsAndUseUtcQueueTimes(string range, int count, string first)
    {
        await using var host = new TestHost();
        var chart = host.Runs.Activity(Now.ToOffset(TimeSpan.FromHours(-7)), range);
        Assert.Equal(count, chart.Periods.Length);
        Assert.Equal(first, chart.Periods[0].Key);
        Assert.All(chart.Periods, period => Assert.Equal(0, period.Total));
        Assert.Equal(0, chart.Peak);
        Assert.False(chart.Refresh);
    }

    [Fact]
    public async Task CountsAndDrillDownAgreeAcrossBoundariesAndTheLatestFiftyLimit()
    {
        await using var host = new TestHost();
        var job = host.Jobs.Upload("Clock", "Run();");
        var hour = Now.AddMinutes(-30);
        void Add(DateTimeOffset queued, RunStatus status)
        {
            var run = host.Runs.Create(job, RunTrigger.Test);
            host.Runs.Save(run with { QueuedAt = queued, Status = status });
        }

        Add(hour.AddHours(-24), RunStatus.Failed);
        Add(hour.AddTicks(-1), RunStatus.TimedOut);
        Add(hour, RunStatus.Queued);
        Add(hour.AddSeconds(1), RunStatus.Running);
        Add(hour.AddMinutes(2), RunStatus.CleanupFailed);
        Add(hour.AddMinutes(3), RunStatus.Interrupted);
        Add(hour.AddMinutes(4), RunStatus.SaveFailed);
        for (var i = 0; i < 51; i++)
        {
            Add(hour.AddMinutes(5), RunStatus.Succeeded);
        }

        var chart = host.Runs.Activity(Now, "24h");
        var last = chart.Periods[^1];
        Assert.True(chart.Refresh);
        Assert.Equal(56, chart.Peak);
        Assert.Equal(57, chart.Periods.Sum(slot => slot.Total));
        Assert.Equal(1, chart.Periods[^2].Issues);
        Assert.Equal(51, last.Succeeded);
        Assert.Equal(2, last.Active);
        Assert.Equal(3, last.Issues);
        Assert.Equal(50, host.Runs.List(50, last).Count);
        Assert.Equal([RunStatus.CleanupFailed, RunStatus.Interrupted, RunStatus.SaveFailed],
            host.Runs.List(50, last, issuesOnly: true).OrderBy(run => run.QueuedAt).Select(run => run.Status));

        Assert.Equal(4, chart.Window.Issues);
        Assert.Equal(4, host.Runs.List(50, chart.Window, issuesOnly: true).Count);
        Assert.Equal(5, host.Runs.List(50, issuesOnly: true).Count);

        var today = host.Runs.Activity(Now, "7d").Periods[^1];
        Assert.Equal(57, today.Total);
        Assert.Equal(4, host.Runs.List(50, today, issuesOnly: true).Count);
    }
}
