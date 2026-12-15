using Verk.Client;

namespace Verk.Host.Tests;

public sealed class RunPayloadTests
{
    [Fact]
    public void ExistingClientsCanConstructAndDeconstructSevenValues()
    {
        var credentials = new Dictionary<string, string>();
        var variables = new Dictionary<string, string> { ["region"] = "north" };
        var smtp = new SmtpServer("mail.example.com", 587, null, null, "app@example.com");
        var payload = new RunPayload("run", "/out/result.json", credentials, variables, "/out/state.json", "42", smtp);

        var (runId, resultPath, grants, settings, statePath, state, server) = payload;

        Assert.Equal("run", runId);
        Assert.Equal("/out/result.json", resultPath);
        Assert.Same(credentials, grants);
        Assert.Same(variables, settings);
        Assert.Equal("/out/state.json", statePath);
        Assert.Equal("42", state);
        Assert.Equal(smtp, server);
    }

    [Fact]
    public void AppDatabasePathSurvivesJsonRoundTrip()
    {
        var payload = new RunPayload("run", "/out/result.json", new Dictionary<string, string>(),
            new Dictionary<string, string>(), "/out/state.json", null)
        {
            DatabasePath = "/out/database.db",
        };

        var parsed = RunPayload.Parse(payload.ToJson());

        Assert.Equal("/out/database.db", parsed.DatabasePath);
    }

    [Fact]
    public void PayloadFromOlderHostHasNoDatabasePath()
    {
        var parsed = RunPayload.Parse("""
            {
                "runId": "run",
                "resultPath": "/out/result.json",
                "credentials": {},
                "variables": {},
                "statePath": "/out/state.json",
                "state": "42",
                "smtp": null
            }
            """);

        Assert.Null(parsed.DatabasePath);
        Assert.Equal("42", parsed.State);
    }
}
