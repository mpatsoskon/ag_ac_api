using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Http;

/// <summary>The settings every external API has; each API's options class sets its own defaults.</summary>
public abstract class ExternalApiOptions
{
    [Required, Url]
    public string BaseUrl { get; set; } = "";

    [Range(1, 600)]
    public int AttemptTimeoutSeconds { get; set; }

    [Range(1, 600)]
    public int TotalTimeoutSeconds { get; set; }

    [Range(1, 10)]
    public int MaxRetries { get; set; } = 2;

    [ValidateObjectMembers]
    public RateLimitOptions RateLimit { get; set; } = new();

    public ExternalApiPolicy ToPolicy(SourcesOptions sources, int? maxInFlight = null) => new(
        TimeSpan.FromSeconds(AttemptTimeoutSeconds),
        TimeSpan.FromSeconds(TotalTimeoutSeconds),
        MaxRetries,
        TimeSpan.FromMilliseconds(sources.Retry.BaseDelayMs),
        TimeSpan.FromSeconds(sources.Retry.MaxRetryAfterSeconds),
        RateLimit.ToSettings(),
        maxInFlight,
        sources.CircuitBreaker.ToSettings());
}
