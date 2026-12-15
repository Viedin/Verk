using Verk.Api;
using Verk.Host.Features.Apps;
using Verk.Host.Features.Runs;

namespace Verk.Host.Features.Jobs;

public sealed class JobActions(JobStore jobs, RunStore runs, RunLauncher launcher, JobSchedule schedule, AppManager apps)
{
    public IReadOnlyList<JobInfo> List(HttpRequest request)
    {
        var latestRuns = runs.LatestPerJob();

        return jobs.List().Select(job => new JobInfo(
            job.Id,
            job.Deployed?.Number,
            job.Draft?.Number,
            job.Deployed?.Schedule,
            schedule.Next(job.Deployed),
            latestRuns.TryGetValue(job.Id, out var run) ? RunsApi.Describe(run, request) : null,
            ApiLinks.To(request, job.ManageUrl),
            job.IsApp,
            job.Deployed is { IsApp: true } ? apps.Describe(job.Id).Status : null,
            job.Current.IsWidget)).ToList();
    }

    public JobSourceInfo GetSource(string name, string version = "deployed")
    {
        if (!KeyName.IsValid(name))
        {
            throw new ApiProblem(StatusCodes.Status400BadRequest, $"'{name}' isn't a valid job name.", KeyName.Rule);
        }

        var job = jobs.Find(name) ?? throw new ApiProblem(StatusCodes.Status404NotFound,
            $"There is no job, widget or app named '{name}'. Check the name with list_jobs.");
        var selected = version switch
        {
            "deployed" => job.Deployed ?? throw new ApiProblem(StatusCodes.Status404NotFound,
                $"'{name}' has no deployed version. Request the draft instead."),
            "draft" => job.Draft ?? throw new ApiProblem(StatusCodes.Status404NotFound,
                $"'{name}' has no draft. Request the deployed version instead."),
            "latest" => job.Latest,
            _ => throw new ApiProblem(StatusCodes.Status400BadRequest, "Choose deployed, draft or latest for version."),
        };

        return new JobSourceInfo(name, selected.Number, selected.DeployedAt is not null, selected.Kind,
            selected.Source, selected.Pages, job.Draft?.Number, selected.Id);
    }

    public RunInfo Test(string name, JobSourceRequest code, HttpRequest request)
    {
        var source = Validate(name, code);

        var version = jobs.SavePrepared(name, source, code.Pages, code.ExpectedRevision);
        return launcher.TryTest(version, out var run, out var problem)
            ? RunsApi.Describe(run, request)
            : throw new ApiProblem(StatusCodes.Status409Conflict, problem, SettingsHint(request));
    }

    public async Task<DeployResult> DeployAsync(string name, JobSourceRequest code, HttpRequest request)
    {
        var source = Validate(name, code);

        var job = jobs.Find(name)
            ?? throw new ApiProblem(StatusCodes.Status404NotFound, $"There is no job '{name}' yet. Test it first; that uploads it.");
        var latest = job.Latest;

        if (!latest.Matches(source, code.Pages))
        {
            throw new ApiProblem(StatusCodes.Status409Conflict, "The program or pages differ from the latest version. Test the complete set of files, then deploy.");
        }

        var alreadyDeployed = latest.Id == job.Deployed?.Id;
        await apps.DeployAsync(name, latest.Id);

        return new DeployResult(name, latest.Number, alreadyDeployed, ApiLinks.To(request, JobSummary.ManagePath(name, latest.IsApp)),
            latest.IsApp ? apps.Describe(name).Url : null);
    }

    public RunInfo Run(string name, HttpRequest request) =>
        launcher.TryRun(name, out var run, out var problem)
            ? RunsApi.Describe(run, request)
            : throw new ApiProblem(StatusCodes.Status409Conflict, problem,
                jobs.Find(name)?.Deployed is { IsApp: false } ? SettingsHint(request) : null);

    private static string Validate(string name, JobSourceRequest code)
    {
        if (!KeyName.IsValid(name))
        {
            throw new ApiProblem(StatusCodes.Status400BadRequest, $"'{name}' isn't a valid job name.", KeyName.Rule);
        }

        if (string.IsNullOrEmpty(code.Source))
        {
            throw new ApiProblem(StatusCodes.Status400BadRequest, "The job's code is empty.");
        }

        var source = JobSource.Prepare(code.Source);
        if ((JobSource.Problem(source) ?? JobPages.Problem(source, code.Pages)) is { } problem)
        {
            throw new ApiProblem(StatusCodes.Status400BadRequest, problem);
        }
        return source;
    }

    private static string SettingsHint(HttpRequest request) =>
        $"Set missing credentials at {ApiLinks.To(request, "credentials")} and variables at {ApiLinks.To(request, "variables")}.";
}
