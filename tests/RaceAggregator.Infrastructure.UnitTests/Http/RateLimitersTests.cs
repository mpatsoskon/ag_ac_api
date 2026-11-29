using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.UnitTests.Http;

public class RateLimitersTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Disposing_the_in_flight_limiter_releases_requests_waiting_on_either_part(bool disposeAsync)
    {
        // Two tokens and one permit: the second request waits for the permit, the third for a token.
        var limiter = RateLimiters.Create(new RateLimitSettings(TokenLimit: 2, TokensPerPeriod: 1, PeriodSeconds: 3600, QueueLimit: 10), maxInFlight: 1);
        using var held = await limiter.AcquireAsync(1, TestContext.Current.CancellationToken);
        var waitingForPermit = limiter.AcquireAsync(1, TestContext.Current.CancellationToken).AsTask();
        var waitingForToken = limiter.AcquireAsync(1, TestContext.Current.CancellationToken).AsTask();
        waitingForPermit.IsCompleted.ShouldBeFalse();
        waitingForToken.IsCompleted.ShouldBeFalse();

        if (disposeAsync)
        {
            await limiter.DisposeAsync();
        }
        else
        {
            limiter.Dispose();
        }

        // A disposed limiter refuses what is queued on it, so a part left undisposed would leave its waiter hanging.
        (await waitingForPermit.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).IsAcquired.ShouldBeFalse();
        (await waitingForToken.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).IsAcquired.ShouldBeFalse();
    }
}
