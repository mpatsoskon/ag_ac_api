using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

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

    [Range(0, 10)]
    public int MaxRetries { get; set; } = 2;

    [ValidateObjectMembers]
    public JolpicaRateLimitOptions RateLimit { get; set; } = new();
}

public sealed class JolpicaRateLimitOptions
{
    [Range(1, 1000)]
    public int TokenLimit { get; set; } = 3;

    [Range(1, 1000)]
    public int TokensPerPeriod { get; set; } = 1;

    [Range(0.1, 3600)]
    public double PeriodSeconds { get; set; } = 2;

    [Range(0, 10_000)]
    public int QueueLimit { get; set; } = 20;
}
