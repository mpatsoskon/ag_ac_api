namespace RaceAggregator.Infrastructure.Http;

public sealed record CircuitBreakerSettings(double FailureRatio, int MinimumThroughput, TimeSpan SamplingDuration, TimeSpan BreakDuration);

public sealed record ExternalApiPolicy(
    TimeSpan AttemptTimeout,
    TimeSpan TotalTimeout,
    int MaxRetries,
    TimeSpan RetryBaseDelay,
    TimeSpan MaxRetryAfter,
    RateLimitSettings RateLimit,
    int? MaxInFlight,
    CircuitBreakerSettings Breaker)
{
    public void Validate()
    {
        if (AttemptTimeout > TotalTimeout)
        {
            throw new InvalidOperationException(
                $"The attempt timeout ({AttemptTimeout}) must not be longer than the total timeout ({TotalTimeout}).");
        }

        if (Breaker.SamplingDuration < AttemptTimeout * 2)
        {
            throw new InvalidOperationException(
                $"The circuit breaker's sampling duration ({Breaker.SamplingDuration}) must be at least twice the attempt timeout ({AttemptTimeout}).");
        }

        if (MaxRetries < 1)
        {
            throw new InvalidOperationException($"MaxRetries must be at least 1, not {MaxRetries}.");
        }
    }
}
