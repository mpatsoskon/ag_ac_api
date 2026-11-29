using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Application.Anomalies;

public sealed record AnomalySettings(double Threshold = 1.5, int MinRecentRequests = 5, int MinBaselineRequests = 20);

public sealed record Anomaly(string Api, double RecentAvgMs, double BaselineAvgMs, double Ratio, long RecentCount, long BaselineCount);

public static class AnomalyRule
{
    public static Anomaly? Evaluate(ApiStatistics api, AnomalySettings settings)
    {
        var recent = api.Recent;
        var baseline = api.Baseline;
        if (recent.AverageMs is not { } recentAvg || baseline.AverageMs is not { } baselineAvg
            || recent.Count < settings.MinRecentRequests || baseline.Count < settings.MinBaselineRequests)
        {
            return null;
        }

        if (recentAvg <= baselineAvg * settings.Threshold)
        {
            return null;
        }

        return new Anomaly(api.Name, recentAvg, baselineAvg, recentAvg / baselineAvg, recent.Count, baseline.Count);
    }
}
