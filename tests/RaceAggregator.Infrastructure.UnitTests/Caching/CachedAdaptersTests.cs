using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Infrastructure.Caching;

namespace RaceAggregator.Infrastructure.UnitTests.Caching;

public sealed class CachedAdaptersTests
{
    private static readonly CacheOptions Options = new();

    private static HybridCache NewCache() =>
        new ServiceCollection().AddHybridCache().Services.BuildServiceProvider().GetRequiredService<HybridCache>();

    private sealed class CountingSource(Func<int, Task<Season>> script) : IRaceResultsSource
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public Task<Season> GetSeasonAsync(int season, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            return script(season);
        }
    }

    private static Season Empty(int year) => new(year, []);

    [Fact]
    public async Task A_hit_makes_no_second_call()
    {
        var inner = new CountingSource(year => Task.FromResult(Empty(year)));
        var cached = new CachedRaceResults(inner, "jolpica", NewCache(), Options);

        await cached.GetSeasonAsync(2024, TestContext.Current.CancellationToken);
        await cached.GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        inner.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Failures_are_not_cached()
    {
        var attempt = 0;
        var inner = new CountingSource(year => ++attempt == 1
            ? throw new SourceUnavailableException("jolpica", SourceFailure.ProviderError)
            : Task.FromResult(Empty(year)));
        var cached = new CachedRaceResults(inner, "jolpica", NewCache(), Options);

        await Should.ThrowAsync<SourceUnavailableException>(
            () => cached.GetSeasonAsync(2024, TestContext.Current.CancellationToken));
        var season = await cached.GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        season.Year.ShouldBe(2024);
        inner.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task Concurrent_identical_calls_share_one_upstream_call()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inner = new CountingSource(async year =>
        {
            await gate.Task;
            return Empty(year);
        });
        var cached = new CachedRaceResults(inner, "jolpica", NewCache(), Options);

        var calls = Enumerable.Range(0, 10)
            .Select(_ => cached.GetSeasonAsync(2024, TestContext.Current.CancellationToken))
            .ToArray();
        gate.SetResult();
        await Task.WhenAll(calls);

        inner.Calls.ShouldBe(1);
    }
}
