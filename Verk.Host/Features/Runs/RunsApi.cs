using Verk.Api;

namespace Verk.Host.Features.Runs;

public static class RunsApi
{
    public static IEndpointRouteBuilder MapRunsApi(this IEndpointRouteBuilder api)
    {
        api.MapGet("/runs/{id}", (string id, int? logsFrom, RunStore runs, HttpRequest request) => Progress(runs, id, logsFrom ?? 0, request));
        return api;
    }

    public static RunInfo Describe(Run run, HttpRequest request) =>
        new(
            run.Id,
            run.JobId,
            run.VersionNumber,
            run.Trigger.ToString(),
            run.Status.ToString(),
            run.IsFinished,
            run.ExitCode,
            run.Error,
            run.QueuedAt,
            run.FinishedAt,
            ApiLinks.To(request, $"runs/{run.Id}"));

    public static RunProgress Progress(RunStore runs, string id, int logsFrom, HttpRequest request)
    {
        var run = runs.Find(id) ?? throw new ApiProblem(StatusCodes.Status404NotFound, $"There is no run '{id}'.");
        var logs = runs.ReadLogs(id) ?? "";
        var from = Math.Clamp(logsFrom, 0, logs.Length);

        return new RunProgress(Describe(run, request), logs[from..], logs.Length,
            run.IsFinished ? runs.ReadResult(id) : null,
            run.IsFinished ? runs.ReadReport(id) : null);
    }
}
