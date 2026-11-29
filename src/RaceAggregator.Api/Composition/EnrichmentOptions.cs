using System.ComponentModel.DataAnnotations;

namespace RaceAggregator.Api.Composition;

public sealed class EnrichmentOptions
{
    public const string SectionName = "Enrichment";

    [Range(1, 600)]
    public int TrackTimeLimitSeconds { get; set; } = 30;

    [Range(1, 600)]
    public int WeatherTimeLimitSeconds { get; set; } = 30;

    [Range(1, 600)]
    public int ArticlesTimeLimitSeconds { get; set; } = 20;
}
