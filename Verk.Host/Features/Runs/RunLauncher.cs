using System.Diagnostics.CodeAnalysis;
using Verk.Host.Features.Credentials;
using Verk.Host.Features.Jobs;
using Verk.Host.Features.Settings;
using Verk.Host.Features.Variables;

namespace Verk.Host.Features.Runs;

public sealed class RunLauncher(JobStore jobs, CredentialStore credentials, VariableStore variables, EmailSettingsStore email, RunStore runs, RunQueue queue)
{
    public string? ProblemWith(JobVersion version)
    {
        if (version.IsApp && JobSource.Schedule(version.Source) is not null)
        {
            return "Remove the schedule line. Apps run continuously after deployment.";
        }

        string[] problems =
        [
            .. Describe("credentials", credentials.Missing(version.Inputs.Credentials)),
            .. Describe("variables", variables.Missing(version.Inputs.Variables)),
            .. EmailProblem(version),
        ];

        return problems is [] ? null : string.Join(" ", problems);
    }

    public string? RunProblem(JobSummary job) =>
        job.Deployed is { } deployed ? ProblemWith(deployed) : "Not deployed yet. Test the draft, then deploy it.";

    public bool TryRun(string jobId, [NotNullWhen(true)] out Run? run, [NotNullWhen(false)] out string? problem) =>
        TryStart(jobs.Find(jobId)?.Deployed, RunTrigger.Manual, out run, out problem);

    public bool TryTest(JobVersion? version, [NotNullWhen(true)] out Run? run, [NotNullWhen(false)] out string? problem) =>
        TryStart(version, RunTrigger.Test, out run, out problem);

    public Run StartScheduled(JobVersion version)
    {
        if (TryStart(version, RunTrigger.Schedule, out var run, out var problem))
        {
            return run;
        }

        var failed = runs.Create(version, RunTrigger.Schedule).Finish(RunStatus.Failed, error: problem);
        runs.Save(failed);
        return failed;
    }

    private bool TryStart(JobVersion? version, RunTrigger trigger, [NotNullWhen(true)] out Run? run, [NotNullWhen(false)] out string? problem)
    {
        run = null;

        if (version is null)
        {
            problem = trigger == RunTrigger.Test ? "There is no draft to test." : "This job isn't deployed.";
            return false;
        }

        problem = version.IsApp && trigger != RunTrigger.Test
            ? "This is a web app. Use Start on its page or 'verk start <name>'."
            : ProblemWith(version);

        if (problem is not null)
        {
            return false;
        }

        run = runs.Create(version, trigger);
        queue.Enqueue(run.Id);
        return true;
    }

    private IEnumerable<string> EmailProblem(JobVersion version) =>
        version.Inputs.UsesEmail && !email.IsSet() ? ["Email isn't set up. Set up the mail server on the Settings page."] : [];

    private static IEnumerable<string> Describe(string kind, IReadOnlyList<string> missing) =>
        missing is [] ? [] : [$"Missing {kind}: {string.Join(", ", missing)}."];
}
