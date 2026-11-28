using System.ComponentModel.DataAnnotations;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenMeteo;

public sealed class OpenMeteoOptions : ExternalApiOptions
{
    public const string SectionName = "Sources:OpenMeteo";

    public OpenMeteoOptions()
    {
        BaseUrl = "https://archive-api.open-meteo.com/";
        AttemptTimeoutSeconds = 5;
        TotalTimeoutSeconds = 20;
        RateLimit = new() { TokenLimit = 10, TokensPerPeriod = 5, PeriodSeconds = 1, QueueLimit = 50 };
    }

    [Range(1, int.MaxValue)]
    public int MaxConcurrency { get; set; } = 8;
}
