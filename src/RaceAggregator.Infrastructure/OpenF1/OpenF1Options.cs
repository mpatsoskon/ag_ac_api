using System.ComponentModel.DataAnnotations;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenF1;

public sealed class OpenF1Options : ExternalApiOptions
{
    public const string SectionName = "Sources:OpenF1";

    public OpenF1Options()
    {
        BaseUrl = "https://api.openf1.org/v1/";
        AttemptTimeoutSeconds = 10;
        TotalTimeoutSeconds = 30;
        RateLimit = new() { TokenLimit = 2, TokensPerPeriod = 1, PeriodSeconds = 2.3, QueueLimit = 10 };
    }

    // No default: a missing value fails validation at startup instead of quietly choosing a year.
    [Range(2018, 2100)]
    public int FirstSeason { get; set; }
}
