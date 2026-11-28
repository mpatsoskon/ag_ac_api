using System.Globalization;
using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Api.Contracts;

/// <summary>Request counts and response times per external API since the service started.</summary>
public sealed record StatisticsResponse(DateTime Since, IReadOnlyList<ApiStatisticsResponse> Apis)
{
    public static StatisticsResponse From(RequestStatisticsSnapshot snapshot, BucketThresholds thresholds) => new(
        ContractValues.Time(snapshot.Since),
        [.. snapshot.Apis.Select(api => ApiStatisticsResponse.From(api, thresholds))]);
}

/// <summary>One external API: every outbound attempt counts, including retries and failures.</summary>
public sealed record ApiStatisticsResponse(
    string Name,
    long TotalRequests,
    long FailedRequests,
    double? AverageResponseTimeMs,
    BucketsResponse Buckets)
{
    public static ApiStatisticsResponse From(ApiStatistics api, BucketThresholds thresholds)
    {
        var fast = FormatMs(thresholds.FastBelowMs);
        var slow = FormatMs(thresholds.SlowAboveMs);
        return new(
            api.Name,
            api.TotalRequests,
            api.FailedRequests,
            ContractValues.Round2(api.AverageResponseTimeMs),
            new BucketsResponse(
                BucketResponse.From($"< {fast} ms", api.Fast),
                BucketResponse.From($"{fast}–{slow} ms", api.Average),
                BucketResponse.From($"> {slow} ms", api.Slow)));
    }

    private static string FormatMs(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

public sealed record BucketsResponse(BucketResponse Fast, BucketResponse Average, BucketResponse Slow);

/// <summary>The requests whose duration fell in one range, and their average duration.</summary>
public sealed record BucketResponse(string Range, long Requests, double? AverageResponseTimeMs)
{
    public static BucketResponse From(string range, BucketStatistics bucket) =>
        new(range, bucket.Requests, ContractValues.Round2(bucket.AverageResponseTimeMs));
}
