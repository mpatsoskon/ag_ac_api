using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Caching.Hybrid;

namespace RaceAggregator.Infrastructure.Caching;

public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    [Range(1, 3650)]
    public int DefaultTtlDays { get; set; } = 30;

    [Range(1, 3650)]
    public int WikipediaTtlDays { get; set; } = 7;

    public HybridCacheEntryOptions CreateDefaultEntry() => Entry(DefaultTtlDays);

    public HybridCacheEntryOptions CreateWikipediaEntry() => Entry(WikipediaTtlDays);

    private static HybridCacheEntryOptions Entry(int ttlDays) => new()
    {
        Expiration = TimeSpan.FromDays(ttlDays),
        LocalCacheExpiration = TimeSpan.FromDays(ttlDays),
    };
}
