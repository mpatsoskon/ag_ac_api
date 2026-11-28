namespace RaceAggregator.Application.Statistics;

public sealed record BucketThresholds(double FastBelowMs = 100, double SlowAboveMs = 200);

public enum PerformanceBucket { Fast, Average, Slow }

public static class PerformanceBuckets
{
    public static PerformanceBucket Classify(TimeSpan duration, BucketThresholds thresholds)
    {
        var milliseconds = duration.TotalMilliseconds;
        if (milliseconds < thresholds.FastBelowMs)
        {
            return PerformanceBucket.Fast;
        }

        return milliseconds <= thresholds.SlowAboveMs ? PerformanceBucket.Average : PerformanceBucket.Slow;
    }
}
