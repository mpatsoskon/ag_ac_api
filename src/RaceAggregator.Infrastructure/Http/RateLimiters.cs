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

        return new OwningChain(
            bucket,
            new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = permits, QueueLimit = settings.QueueLimit }));
    }

    // RateLimiter.CreateChained leaves the limiters it chains undisposed, so the bucket's replenishment timer would outlive it.
    private sealed class OwningChain(RateLimiter first, RateLimiter second) : RateLimiter
    {
        private readonly RateLimiter _chain = CreateChained(first, second);

        public override TimeSpan? IdleDuration => _chain.IdleDuration;

        public override RateLimiterStatistics? GetStatistics() => _chain.GetStatistics();

        protected override RateLimitLease AttemptAcquireCore(int permitCount) => _chain.AttemptAcquire(permitCount);

        protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken) =>
            _chain.AcquireAsync(permitCount, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _chain.Dispose();
                first.Dispose();
                second.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override async ValueTask DisposeAsyncCore()
        {
            await _chain.DisposeAsync();
            await first.DisposeAsync();
            await second.DisposeAsync();
        }
    }
}
