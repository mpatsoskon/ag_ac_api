namespace RaceAggregator.Application.Statistics;

public sealed record RequestStatisticsSnapshot(DateTimeOffset Since, IReadOnlyList<ApiStatistics> Apis);

public sealed record ApiStatistics(
    string Name,
    long TotalRequests,
    long FailedRequests,
    double? AverageResponseTimeMs,
    BucketStatistics Fast,
    BucketStatistics Average,
    BucketStatistics Slow,
    WindowStatistics Recent,
    WindowStatistics Baseline);

public sealed record BucketStatistics(long Requests, double? AverageResponseTimeMs);

public sealed record WindowStatistics(long Count, double? AverageMs);
