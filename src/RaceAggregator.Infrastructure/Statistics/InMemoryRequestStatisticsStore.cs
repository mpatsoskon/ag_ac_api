using System.Collections.Concurrent;
using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Infrastructure.Statistics;

public sealed class InMemoryRequestStatisticsStore(TimeProvider time, StatisticsOptions options) : IRequestStatisticsStore
{
    private readonly ConcurrentDictionary<string, ApiRequestStats> _apis = new();
    private readonly DateTimeOffset _since = time.GetUtcNow();

    public void Register(string api) => _apis.TryAdd(api, new ApiRequestStats(options.WindowMinutes));

    public void Record(string api, TimeSpan duration, bool failed)
    {
        var stats = _apis.GetOrAdd(api, _ => new ApiRequestStats(options.WindowMinutes));
        stats.Record(CurrentMinute(), duration.TotalMilliseconds, failed, PerformanceBuckets.Classify(duration, options.Buckets));
    }

    public RequestStatisticsSnapshot GetSnapshot()
    {
        var minute = CurrentMinute();
        return new RequestStatisticsSnapshot(
            _since,
            [.. _apis.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => entry.Value.Snapshot(entry.Key, minute))]);
    }

    private long CurrentMinute() => time.GetUtcNow().ToUnixTimeSeconds() / 60;
}
