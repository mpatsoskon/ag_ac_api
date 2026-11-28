namespace RaceAggregator.Infrastructure.Http;

public sealed record RateLimitSettings(int TokenLimit, int TokensPerPeriod, double PeriodSeconds, int QueueLimit)
{
    // The bucket refills on a fixed timer whether or not tokens are spent, so a full bucket plus every refill can land in one window.
    public int WorstCaseIn(TimeSpan window) => TokenLimit + TokensPerPeriod * (int)Math.Ceiling(window.TotalSeconds / PeriodSeconds);
}
