using System.Text;

namespace Verk.Host.Features.Runs;

public sealed class RunLog : IAsyncDisposable
{
    private const int MaxLength = 1_000_000;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(1);

    private readonly RunStore runs;
    private readonly string runId;
    private readonly IReadOnlyCollection<string> secrets;
    private readonly StringBuilder text = new();
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stopping = new();
    private readonly Task flushing;
    private bool changed;
    private bool truncated;

    public RunLog(RunStore runs, string runId, IEnumerable<string> secrets)
    {
        this.runs = runs;
        this.runId = runId;
        this.secrets = secrets.SelectMany(secret => secret.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.Ordinal).ToArray();
        flushing = FlushPeriodicallyAsync();
    }

    public void Append(string line)
    {
        lock (gate)
        {
            if (truncated)
            {
                return;
            }

            var redacted = line.Length > MaxLength ? line : Redact(line);
            if (text.Length + redacted.Length > MaxLength)
            {
                text.AppendLine($"[Log truncated at {MaxLength:N0} characters]");
                truncated = true;
            }
            else
            {
                text.AppendLine(redacted);
            }

            changed = true;
        }
    }

    private string Redact(string line)
    {
        // Find every match in the original line, including overlapping occurrences.
        bool[]? masked = null;
        foreach (var secret in secrets)
        {
            for (var index = line.IndexOf(secret, StringComparison.Ordinal); index >= 0;
                index = line.IndexOf(secret, index + 1, StringComparison.Ordinal))
            {
                masked ??= new bool[line.Length];
                masked.AsSpan(index, secret.Length).Fill(true);
            }
        }

        if (masked is null)
        {
            return line;
        }

        var result = new StringBuilder();
        for (var i = 0; i < line.Length; i++)
        {
            if (!masked[i])
            {
                result.Append(line[i]);
            }
            else if (i == 0 || !masked[i - 1])
            {
                result.Append("***");
            }
        }
        return result.ToString();
    }

    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        await flushing;
        Flush();
        stopping.Dispose();
    }

    private async Task FlushPeriodicallyAsync()
    {
        using var timer = new PeriodicTimer(FlushInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stopping.Token))
            {
                Flush();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void Flush()
    {
        string snapshot;

        lock (gate)
        {
            if (!changed)
            {
                return;
            }

            snapshot = text.ToString();
            changed = false;
        }

        runs.SaveLogs(runId, snapshot);
    }
}
