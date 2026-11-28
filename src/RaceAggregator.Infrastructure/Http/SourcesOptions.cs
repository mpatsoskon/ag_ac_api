using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Http;

public sealed class SourcesOptions : IValidatableObject
{
    public const string SectionName = "Sources";

    [Required]
    public string UserAgent { get; set; } = "";

    [ValidateObjectMembers]
    public RetryOptions Retry { get; set; } = new();

    [ValidateObjectMembers]
    public CircuitBreakerOptions CircuitBreaker { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Wikimedia asks for a contact in the User-Agent; the placeholder must be replaced with the repository's account.
        if (UserAgent.Contains("OWNER", StringComparison.Ordinal))
        {
            yield return new ValidationResult(
                "UserAgent still contains the OWNER placeholder; put the repository's GitHub account there.", [nameof(UserAgent)]);
        }
    }
}

public sealed class RetryOptions
{
    [Range(0, 60_000)]
    public int BaseDelayMs { get; set; } = 1000;

    [Range(0, 3600)]
    public int MaxRetryAfterSeconds { get; set; } = 5;
}

public sealed class RateLimitOptions
{
    [Range(1, 1000)]
    public int TokenLimit { get; set; }

    [Range(1, 1000)]
    public int TokensPerPeriod { get; set; }

    [Range(0.1, 3600)]
    public double PeriodSeconds { get; set; }

    [Range(0, 10_000)]
    public int QueueLimit { get; set; }

    public RateLimitSettings ToSettings() => new(TokenLimit, TokensPerPeriod, PeriodSeconds, QueueLimit);
}

// Polly's documented ranges: Polly checks them only when the first request builds the pipeline, so a bad value is caught at startup here.
public sealed class CircuitBreakerOptions
{
    [Range(0.0, 1.0, MinimumIsExclusive = true)]
    public double FailureRatio { get; set; } = 0.5;

    [Range(2, int.MaxValue)]
    public int MinimumThroughput { get; set; } = 5;

    [Range(0.5, 86_400)]
    public double SamplingDurationSeconds { get; set; } = 30;

    [Range(0.5, 86_400)]
    public double BreakDurationSeconds { get; set; } = 30;

    public CircuitBreakerSettings ToSettings() => new(
        FailureRatio,
        MinimumThroughput,
        TimeSpan.FromSeconds(SamplingDurationSeconds),
        TimeSpan.FromSeconds(BreakDurationSeconds));
}
