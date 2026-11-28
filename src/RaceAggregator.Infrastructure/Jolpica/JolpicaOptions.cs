using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Jolpica;

public sealed class JolpicaOptions
{
    public const string SectionName = "Sources:Jolpica";

    [Required, Url]
    public string BaseUrl { get; set; } = "https://api.jolpi.ca/ergast/f1/";

    // Jolpica rejects limits above 100.
    [Range(1, 100)]
    public int PageSize { get; set; } = 100;

    [Range(1, 600)]
    public int AttemptTimeoutSeconds { get; set; } = 8;

    [Range(1, 600)]
    public int TotalTimeoutSeconds { get; set; } = 30;

    [Range(1, 10)]
    public int MaxRetries { get; set; } = 2;

    [ValidateObjectMembers]
    public RateLimitOptions RateLimit { get; set; } = new() { TokenLimit = 3, TokensPerPeriod = 1, PeriodSeconds = 2, QueueLimit = 20 };
}
