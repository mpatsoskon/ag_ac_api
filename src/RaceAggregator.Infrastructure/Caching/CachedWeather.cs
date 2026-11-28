using System.Collections.Immutable;
using Microsoft.Extensions.Caching.Hybrid;
using RaceAggregator.Application.Ports;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Infrastructure.Caching;

public sealed class CachedWeather(IWeatherSource inner, HybridCache cache, CacheOptions options) : IWeatherSource
{
    private readonly HybridCacheEntryOptions _entry = options.CreateDefaultEntry();

    // A failing factory throws through GetOrCreateAsync, so nothing is stored for it.
    public async Task<ImmutableArray<HourlyReading>> GetHourlyAsync(GeoPoint location, DateOnly fromUtc, DateOnly toUtc, CancellationToken ct)
    {
        var cached = await cache.GetOrCreateAsync(
            CacheKeys.Weather(location, fromUtc, toUtc),
            async token => new CachedItems<HourlyReading>(await inner.GetHourlyAsync(location, fromUtc, toUtc, token)),
            _entry,
            cancellationToken: ct);
        return cached.Items;
    }
}
