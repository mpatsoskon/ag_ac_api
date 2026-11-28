using System.Threading.RateLimiting;

namespace RaceAggregator.Infrastructure.Http;

public static class RateLimiters
{
    public static RateLimiter Create(RateLimitSettings settings, int? maxInFlight)
    {
        var bucket = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = settings.TokenLimit,
            TokensPerPeriod = settings.TokensPerPeriod,
            ReplenishmentPeriod = TimeSpan.FromSeconds(settings.PeriodSeconds),
            QueueLimit = settings.QueueLimit,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });
        if (maxInFlight is not int permits)
        {
            return bucket;
        }

        return RateLimiter.CreateChained(
            bucket,
            new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = permits, QueueLimit = settings.QueueLimit }));
    }
}
