using System.Text.Json;

namespace Verk.Client;

public sealed partial class Job
{
    public const string HostedVariable = "VERK_HOSTED";

    private static readonly Setting CredentialSetting = new("Credential", "VERK_CREDENTIAL_");
    private static readonly Setting VariableSetting = new("Variable", "VERK_VARIABLE_");

    private const string LocalStateVariable = "VERK_STATE";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly RunPayload? payload;

    private Job(RunPayload? payload) => this.payload = payload;

    public string RunId => payload?.RunId ?? "local";

    public bool IsLocal => payload is null;

    public string DatabasePath => payload is null
        ? Path.GetFullPath("database.db")
        : payload.DatabasePath ?? throw new InvalidOperationException("Use an app folder with Run.cs and Pages/Home.razor to keep a database.");

    public static async Task<Job> StartAsync() =>
        Environment.GetEnvironmentVariable(HostedVariable) is null
            ? new Job(payload: null)
            : new Job(RunPayload.Parse(await Console.In.ReadToEndAsync()));

    public string Credential(string key) => Read(CredentialSetting, payload?.Credentials, key);

    public string Variable(string key) => Read(VariableSetting, payload?.Variables, key);

    public async Task SetResultAsync<T>(T result)
    {
        var json = JsonSerializer.Serialize(result, Json);

        if (payload is null)
        {
            Console.WriteLine(json);
            return;
        }

        await File.WriteAllTextAsync(payload.ResultPath, json);
    }

    public T? GetState<T>()
    {
        var json = payload is null ? Environment.GetEnvironmentVariable(LocalStateVariable) : payload.State;
        return string.IsNullOrEmpty(json) ? default : JsonSerializer.Deserialize<T>(json, Json);
    }

    public async Task SetStateAsync<T>(T state)
    {
        var json = JsonSerializer.Serialize(state, Json);

        if (payload is null)
        {
            await Console.Error.WriteLineAsync($"State to keep (not saved when run locally):{Environment.NewLine}{json}");
            return;
        }

        await File.WriteAllTextAsync(payload.StatePath, json);
    }

    private static string LocalVariableName(string prefix, string key) =>
        prefix + string.Concat(key.Select(character => char.IsAsciiLetterOrDigit(character) ? char.ToUpperInvariant(character) : '_'));

    private static string Read(Setting setting, IReadOnlyDictionary<string, string>? granted, string key)
    {
        if (granted is null)
        {
            var name = LocalVariableName(setting.LocalPrefix, key);
            return Environment.GetEnvironmentVariable(name) is { Length: > 0 } local
                ? local
                : throw new KeyNotFoundException($"{setting.Noun} '{key}' is not set. Set the {name} environment variable to run locally.");
        }

        return granted.TryGetValue(key, out var value)
            ? value
            : throw new KeyNotFoundException(
                $"{setting.Noun} '{key}' wasn't found in the job's code when it was uploaded. Write the name as text in the call, like job.{setting.Noun}(\"{key}\"), and upload the job again.");
    }

    private sealed record Setting(string Noun, string LocalPrefix);
}
