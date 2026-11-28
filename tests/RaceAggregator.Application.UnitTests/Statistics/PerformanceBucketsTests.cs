using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Application.UnitTests.Statistics;

public sealed class PerformanceBucketsTests
{
    [Theory]
    [InlineData(99.9, PerformanceBucket.Fast)]
    [InlineData(100, PerformanceBucket.Average)]
    [InlineData(200, PerformanceBucket.Average)]
    [InlineData(200.1, PerformanceBucket.Slow)]
    public void Buckets_follow_the_brief(double milliseconds, PerformanceBucket expected) =>
        PerformanceBuckets.Classify(TimeSpan.FromMilliseconds(milliseconds), new BucketThresholds())
            .ShouldBe(expected);
}
