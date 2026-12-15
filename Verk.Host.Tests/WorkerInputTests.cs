using Verk.Host.Features.Jobs;
using Verk.Host.Features.Runs;
using Microsoft.AspNetCore.Http;

namespace Verk.Host.Tests;

public sealed class WorkerInputTests
{
    [Theory]
    [InlineData("other.invalid", 587, "alice")]
    [InlineData("mail.invalid", 25, "alice")]
    [InlineData("mail.invalid", 587, "bob")]
    public async Task ChangingSmtpAccountRequiresPasswordOrDisablingSignIn(string server, int port, string user)
    {
        await using var host = new TestHost();
        var mail = host.Mail;
        mail.Save(new() { Host = "mail.invalid", Username = "alice", Password = "original", From = "a@example.org" });
        mail.Save(new() { Host = "MAIL.invalid", Username = "alice", From = "b@example.org" });
        var before = mail.Resolve()!;
        Assert.Equal("original", before.Password);
        Assert.Equal("b@example.org", before.From);

        Assert.Throws<ApiProblem>(() => mail.Save(new() { Host = server, Port = port, Username = user, From = before.From }));
        Assert.Equal(before, mail.Resolve());
        mail.Save(new() { Host = server, Port = port, Username = user, Password = "replacement", From = before.From });
        Assert.Equal("replacement", mail.Resolve()!.Password);
        mail.Save(new() { Host = server, Port = port, From = before.From });
        Assert.Null(mail.Resolve()!.Password);
        Assert.Null(mail.Resolve()!.Username);
    }

    [Theory]
    [InlineData("short", "short-long")]
    [InlineData("short-long", "short")]
    public async Task LogMasksEntireOverlapsAndRepeatedOccurrences(string first, string second)
    {
        await using var host = new TestHost();
        var run = host.Runs.Create(host.Jobs.Upload("Hello", "Print();"), RunTrigger.Test);
        await using (var log = new RunLog(host.Runs, run.Id, [first, second, "abcd", "cdef", "aba", "one\ntwo"]))
        {
            log.Append("start short-long abcdef short-long ababa one two end");
        }
        Assert.Equal("start *** *** *** *** *** *** end", host.Runs.ReadLogs(run.Id)!.Trim());
    }

    [Fact]
    public async Task OnlyActiveCallsWithLiteralKeysReachSettingsAndWorker()
    {
        await using var host = new TestHost();
        host.Credentials.Set("token", "dummy");
        host.Variables.Set("count", "7");
        const string source = """
            // job.Credential("comment");
            /* job.SendEmailAsync(); */
            var example = "job.Variable(\"example\")";
            #if false
            job.Credential("disabled");
            #endif
            job.Credential(key: "to\u006ben");
            job.Variable
                (@"count");
            job.Variable(example);
            """;
        var run = host.Actions.Test("Settings", new(source), new DefaultHttpContext().Request);
        var job = host.Jobs.Find("Settings")!;
        Assert.Equal(["token"], job.Credentials);
        Assert.Equal(["count"], job.Variables);
        Assert.False(job.UsesEmail);
        Assert.True(JobSource.Inspect("await job.SendEmailAsync (message);").UsesEmail);
        host.Workers.Create = (_, _) =>
        {
            var worker = new TestWorker();
            worker.Complete(0);
            return worker;
        };
        await host.Executor.ExecuteAsync(run.Id, CancellationToken.None);
        var payload = host.Workers.LastPayload!;
        Assert.Equal("dummy", Assert.Single(payload.Credentials).Value);
        Assert.Equal("7", Assert.Single(payload.Variables).Value);
        Assert.Null(payload.Smtp);
    }

    [Theory]
    [InlineData(RunTrigger.Schedule)]
    [InlineData(RunTrigger.Manual)]
    public async Task ClearWaitsForStateWriterAndNextWorkerStartsEmpty(RunTrigger trigger)
    {
        await using var host = new TestHost();
        var version = host.Jobs.Upload("Tracker", "Run();");
        host.Jobs.Deploy(version.JobId, version.Id);
        host.Runs.SaveCompleted(host.Runs.Create(version, trigger).Start().Finish(RunStatus.Succeeded), null, "1");
        var paused = new TestWorker();
        host.Workers.Create = (_, workspace) =>
        {
            File.WriteAllText(Path.Combine(workspace.Output, "state.json"), "2");
            return paused;
        };
        var running = host.Executor.ExecuteAsync(host.Runs.Create(version, trigger).Id, CancellationToken.None);
        Assert.Equal("1", host.Workers.LastPayload?.State);
        Assert.False(host.Jobs.TryClearState(version.JobId));
        paused.Complete(0);
        await running;
        Assert.Equal("2", host.Jobs.FindState(version.JobId)?.Value);
        Assert.True(host.Jobs.TryClearState(version.JobId));
        var next = host.Runs.Create(version, trigger);
        await host.Executor.ExecuteAsync(next.Id, CancellationToken.None);
        Assert.Equal(next.Id, host.Workers.LastPayload?.RunId);
        Assert.Null(host.Workers.LastPayload?.State);
    }
}
