using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Infrastructure.Streaming;

public sealed partial class StreamConversionService
{
    public Task CleanupAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CleanupHls();
        return Task.CompletedTask;
    }
}
