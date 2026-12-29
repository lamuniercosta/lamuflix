using System.Threading;
using System.Threading.Tasks;

namespace LamuFlix.Core.Ports;

public interface IRecommendationRowsVersionSource
{
    Task<string> GetVersionAsync(CancellationToken ct);
}
