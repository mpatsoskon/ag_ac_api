using System.ComponentModel.DataAnnotations;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Jolpica;

public sealed class JolpicaOptions : ExternalApiOptions
{
    public const string SectionName = "Sources:Jolpica";

    public JolpicaOptions()
    {
        BaseUrl = "https://api.jolpi.ca/ergast/f1/";
        AttemptTimeoutSeconds = 8;
        TotalTimeoutSeconds = 30;
        RateLimit = new() { TokenLimit = 3, TokensPerPeriod = 1, PeriodSeconds = 2, QueueLimit = 20 };
    }

    // Jolpica rejects limits above 100.
    [Range(1, 100)]
    public int PageSize { get; set; } = 100;
}
