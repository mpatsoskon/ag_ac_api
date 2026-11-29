using RaceAggregator.Application.Anomalies;
using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Application.UnitTests.Statistics;

public sealed class AnomalyRuleTests
{
    private static readonly AnomalySettings Settings = new();

    private static ApiStatistics Api(WindowStatistics recent, WindowStatistics baseline)
    {
        var none = new BucketStatistics(0, null);
        return new ApiStatistics("open-meteo", recent.Count + baseline.Count, 0, null, none, none, none, recent, baseline);
    }

    [Fact]
    public void Recent_three_times_slower_is_an_anomaly()
    {
        var anomaly = AnomalyRule.Evaluate(Api(new(5, 300), new(20, 100)), Settings);

        anomaly.ShouldNotBeNull();
        anomaly.Api.ShouldBe("open-meteo");
        anomaly.Ratio.ShouldBe(3.0);
        anomaly.RecentAvgMs.ShouldBe(300);
        anomaly.BaselineAvgMs.ShouldBe(100);
        anomaly.RecentCount.ShouldBe(5);
        anomaly.BaselineCount.ShouldBe(20);
    }

    [Theory]
    [InlineData(5, 150, 20, 100)]
    [InlineData(4, 300, 20, 100)]
    [InlineData(5, 300, 19, 100)]
    public void No_anomaly_below_the_rule(long recentCount, double recentAvg, long baselineCount, double baselineAvg)
    {
        AnomalyRule.Evaluate(Api(new(recentCount, recentAvg), new(baselineCount, baselineAvg)), Settings).ShouldBeNull();
    }

    [Fact]
    public void Null_averages_are_not_anomalies()
    {
        AnomalyRule.Evaluate(Api(new(5, null), new(20, 100)), Settings).ShouldBeNull();
        AnomalyRule.Evaluate(Api(new(5, 300), new(20, null)), Settings).ShouldBeNull();
    }
}
