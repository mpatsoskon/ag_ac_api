using System.ComponentModel.DataAnnotations;

namespace RaceAggregator.Infrastructure.Caching;

public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    [Range(1, 3650)]
    public int DefaultTtlDays { get; set; } = 30;

    [Range(1, 3650)]
    public int WikipediaTtlDays { get; set; } = 7;
}
