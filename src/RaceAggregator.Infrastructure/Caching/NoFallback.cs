using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Infrastructure.Caching;

public sealed class NoFallback : IRaceResultsSource
{
    public Task<Season> GetSeasonAsync(int season, CancellationToken ct) =>
        throw new SourceUnavailableException("openf1", SourceFailure.ProviderError, "fallback not available yet");
}
