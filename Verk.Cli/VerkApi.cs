using System.Net.Http.Headers;
using System.Net.Http.Json;
using Verk.Api;

namespace Verk.Cli;

public sealed class VerkApi : IDisposable
{
    private readonly HttpClient http;

    public VerkApi(CliConfig config)
    {
        http = new HttpClient { BaseAddress = new Uri($"{config.Url}/api/"), Timeout = TimeSpan.FromMinutes(6) };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.Token);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("verk-cli");
    }

    public Task<IReadOnlyList<JobInfo>> JobsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<JobInfo>>(HttpMethod.Get, "jobs", body: null, cancellationToken);

    public Task<RunInfo> TestAsync(string job, JobSourceRequest body) =>
        SendAsync<RunInfo>(HttpMethod.Post, $"jobs/{Uri.EscapeDataString(job)}/test", body);

    public Task<DeployResult> DeployAsync(string job, JobSourceRequest body) =>
        SendAsync<DeployResult>(HttpMethod.Post, $"jobs/{Uri.EscapeDataString(job)}/deploy", body);

    public Task<AppInfo> SetAppRunningAsync(string name, bool start) =>
        SendAsync<AppInfo>(HttpMethod.Post, $"apps/{Uri.EscapeDataString(name)}/{(start ? "start" : "stop")}", body: null);

    public Task<RunProgress> RunAsync(string runId, int logsFrom, CancellationToken cancellationToken) =>
        SendAsync<RunProgress>(HttpMethod.Get, $"runs/{Uri.EscapeDataString(runId)}?logsFrom={logsFrom}", body: null, cancellationToken);

    public async Task<string> GuideAsync()
    {
        using var response = await http.GetAsync("guide");
        await EnsureSuccessAsync(response);
        return await response.Content.ReadAsStringAsync();
    }

    public void Dispose() => http.Dispose();

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await http.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response);

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new CliException("Verk sent an empty answer.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var problem = response.Content.Headers.ContentType?.MediaType?.Contains("json") == true
            ? await response.Content.ReadFromJsonAsync<Problem>()
            : null;

        throw new CliException(problem?.Title is { } title
            ? string.Join(Environment.NewLine, new[] { title, problem.Detail }.OfType<string>())
            : $"Verk answered {(int)response.StatusCode} {response.ReasonPhrase}.");
    }

    private sealed record Problem(string? Title, string? Detail);
}
