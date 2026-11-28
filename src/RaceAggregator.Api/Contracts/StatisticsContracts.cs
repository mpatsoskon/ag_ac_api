using System.Globalization;
using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Api.Contracts;

/// <summary>Request counts and response times per external API since the service started.</summary>
public sealed record StatisticsResponse(DateTime Since, IReadOnlyList<ApiStatisticsResponse> Apis)
{
    public static StatisticsResponse From(RequestStatisticsSnapshot snapshot, BucketThresholds thresholds) => new(
        ContractTime(snapshot.Since),
        [.. snapshot.Apis.Select(api => ApiStatisticsResponse.From(api, thresholds))]);

    // Whole seconds in UTC, which System.Text.Json writes as e.g. 2024-11-03T15:49:58Z.
    private static DateTime ContractTime(DateTimeOffset value)
    {
        var ticks = value.UtcTicks + TimeSpan.TicksPerSecond / 2;
        return new DateTime(ticks - ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }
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
            Round2(api.AverageResponseTimeMs),
            new BucketsResponse(
                BucketResponse.From($"< {fast} ms", api.Fast),
                BucketResponse.From($"{fast}–{slow} ms", api.Average),
                BucketResponse.From($"> {slow} ms", api.Slow)));
    }

    internal static double? Round2(double? value) =>
        value is null ? null : Math.Round(value.Value, 2, MidpointRounding.AwayFromZero);

    private static string FormatMs(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

public sealed record BucketsResponse(BucketResponse Fast, BucketResponse Average, BucketResponse Slow);

/// <summary>The requests whose duration fell in one range, and their average duration.</summary>
public sealed record BucketResponse(string Range, long Requests, double? AverageResponseTimeMs)
{
    public static BucketResponse From(string range, BucketStatistics bucket) =>
        new(range, bucket.Requests, ApiStatisticsResponse.Round2(bucket.AverageResponseTimeMs));
}
