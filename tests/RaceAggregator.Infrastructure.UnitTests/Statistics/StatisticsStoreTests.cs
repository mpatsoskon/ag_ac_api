using Microsoft.Extensions.Time.Testing;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Statistics;

namespace RaceAggregator.Infrastructure.UnitTests.Statistics;

public sealed class StatisticsStoreTests
{
    private const string Api = "jolpica";

    private static readonly StatisticsOptions Defaults = new(new BucketThresholds(), 5);

    private static InMemoryRequestStatisticsStore CreateStore(TimeProvider? time = null)
    {
        var store = new InMemoryRequestStatisticsStore(time ?? new FakeTimeProvider(), Defaults);
        store.Register(Api);
        return store;
    }

    private static ApiStatistics Only(RequestStatisticsSnapshot snapshot) => snapshot.Apis.Single();

    [Fact]
    public void Parallel_recorders_lose_nothing()
    {
        var store = CreateStore();

        Parallel.For(0, 80_000, i =>
            store.Record(Api, TimeSpan.FromMilliseconds(i % 3 == 0 ? 50 : 150), failed: i % 10 == 0));

        var stats = Only(store.GetSnapshot());
        stats.TotalRequests.ShouldBe(80_000);
        stats.FailedRequests.ShouldBe(8_000);
        (stats.Fast.Requests + stats.Average.Requests + stats.Slow.Requests).ShouldBe(80_000);
    }

    [Fact]
    public async Task Snapshots_stay_consistent_under_load()
    {
        var store = CreateStore();
        using var stop = new CancellationTokenSource();
        var writers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var i = 0;
            while (!stop.IsCancellationRequested)
            {
                store.Record(Api, TimeSpan.FromMilliseconds(i++ % 3 * 100 + 50), failed: false);
            }
        }, TestContext.Current.CancellationToken)).ToArray();

        for (var n = 0; n < 1_000; n++)
        {
            var stats = Only(store.GetSnapshot());
            (stats.Fast.Requests + stats.Average.Requests + stats.Slow.Requests).ShouldBe(stats.TotalRequests);
        }

        await stop.CancelAsync();
        await Task.WhenAll(writers);
    }

    [Fact]
    public void Zero_requests_give_null_averages()
    {
        var stats = Only(CreateStore().GetSnapshot());

        stats.TotalRequests.ShouldBe(0);
        stats.AverageResponseTimeMs.ShouldBeNull();
        stats.Fast.AverageResponseTimeMs.ShouldBeNull();
        stats.Average.AverageResponseTimeMs.ShouldBeNull();
        stats.Slow.AverageResponseTimeMs.ShouldBeNull();
        stats.Recent.ShouldBe(new WindowStatistics(0, null));
        stats.Baseline.ShouldBe(new WindowStatistics(0, null));
    }

    [Fact]
    public void Recent_window_is_the_current_minute_plus_the_previous_five()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-11-28T10:00:10Z"));
        var store = CreateStore(time);
        for (var i = 0; i < 20; i++)
        {
            store.Record(Api, TimeSpan.FromMilliseconds(100), failed: false);
        }

        time.Advance(TimeSpan.FromMinutes(6));
        for (var i = 0; i < 5; i++)
        {
            store.Record(Api, TimeSpan.FromMilliseconds(300), failed: false);
        }

        var stats = Only(store.GetSnapshot());
        stats.Recent.ShouldBe(new WindowStatistics(5, 300));
        stats.Baseline.ShouldBe(new WindowStatistics(20, 100));
    }

    [Fact]
    public void Quiet_api_shows_no_stale_minutes()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-11-28T10:00:10Z"));
        var store = CreateStore(time);
        store.Record(Api, TimeSpan.FromMilliseconds(120), failed: false);
        store.Record(Api, TimeSpan.FromMilliseconds(80), failed: true);

        time.Advance(TimeSpan.FromMinutes(Defaults.WindowMinutes + 3));

        var stats = Only(store.GetSnapshot());
        stats.Recent.ShouldBe(new WindowStatistics(0, null));
        stats.TotalRequests.ShouldBe(2);
        stats.FailedRequests.ShouldBe(1);
        stats.AverageResponseTimeMs.ShouldBe(100);
        stats.Baseline.ShouldBe(new WindowStatistics(2, 100));
    }
}
