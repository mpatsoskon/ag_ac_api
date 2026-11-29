using System.ComponentModel.DataAnnotations;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Wikipedia;

public sealed class WikipediaOptions : ExternalApiOptions
{
    public const string SectionName = "Sources:Wikipedia";

    public WikipediaOptions()
    {
        BaseUrl = "https://en.wikipedia.org/";
        AttemptTimeoutSeconds = 5;
        TotalTimeoutSeconds = 20;
        RateLimit = new() { TokenLimit = 3, TokensPerPeriod = 1, PeriodSeconds = 1, QueueLimit = 10 };
    }

    [Range(1, int.MaxValue)]
    public int MaxInFlight { get; set; } = 3;
}
