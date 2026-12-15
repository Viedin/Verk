using System.Threading.Channels;

namespace Verk.Host.Features.Runs;

public sealed class RunQueue
{
    private readonly Channel<string> runIds = Channel.CreateUnbounded<string>();

    public void Enqueue(string runId) => runIds.Writer.TryWrite(runId);

    public IAsyncEnumerable<string> ReadAllAsync(CancellationToken cancellationToken) =>
        runIds.Reader.ReadAllAsync(cancellationToken);
}
