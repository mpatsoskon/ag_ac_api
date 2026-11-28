using Microsoft.Extensions.Caching.Hybrid;
using RaceAggregator.Application.Ports;

namespace RaceAggregator.Infrastructure.Caching;

public sealed class CachedTrackData(ITrackDataSource inner, HybridCache cache, CacheOptions options) : ITrackDataSource
{
    private readonly HybridCacheEntryOptions _entry = new()
    {
        Expiration = TimeSpan.FromDays(options.DefaultTtlDays),
        LocalCacheExpiration = TimeSpan.FromDays(options.DefaultTtlDays),
    };

    // A failing factory throws through GetOrCreateAsync, so nothing is stored for it.
    public async Task<SeasonTrackData> GetSeasonAsync(int season, CancellationToken ct) =>
        await cache.GetOrCreateAsync(
            CacheKeys.Track(season),
            async token => await inner.GetSeasonAsync(season, token),
            _entry,
            cancellationToken: ct);
}
