using Microsoft.Extensions.Caching.Hybrid;
using RaceAggregator.Application.Ports;

namespace RaceAggregator.Infrastructure.Caching;

public sealed class CachedRaceResults(
    IRaceResultsSource inner,
    string provider,
    HybridCache cache,
    CacheOptions options) : IRaceResultsSource
{
    private readonly HybridCacheEntryOptions _entry = options.CreateDefaultEntry();

    // A failing factory throws through GetOrCreateAsync, so nothing is stored for it.
    public async Task<Season> GetSeasonAsync(int season, CancellationToken ct) =>
        await cache.GetOrCreateAsync(
            CacheKeys.Season(provider, season),
            async token => await inner.GetSeasonAsync(season, token),
            _entry,
            cancellationToken: ct);
}
