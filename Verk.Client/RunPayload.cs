using System.Text.Json;
using System.Text.Json.Serialization;

namespace Verk.Client;

public sealed record RunPayload(
    string RunId,
    string ResultPath,
    IReadOnlyDictionary<string, string> Credentials,
    IReadOnlyDictionary<string, string> Variables,
    string StatePath,
    string? State,
    SmtpServer? Smtp = null)
{
    public string? DatabasePath { get; init; }

    public string? ReportPath { get; init; }

    public string ToJson() => JsonSerializer.Serialize(this, RunPayloadJson.Default.RunPayload);

    public static RunPayload Parse(string json) =>
        JsonSerializer.Deserialize(json, RunPayloadJson.Default.RunPayload)
        ?? throw new InvalidDataException("The run payload is empty.");
}

public sealed record SmtpServer(string Host, int Port, string? Username, string? Password, string From);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(RunPayload))]
internal sealed partial class RunPayloadJson : JsonSerializerContext;
