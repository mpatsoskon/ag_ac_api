using System.Net;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.Jolpica;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.Caching;

public sealed class CachedAdaptersTests
{
    private static readonly CacheOptions Options = new();

    private static HybridCache NewCache() =>
        new ServiceCollection().AddHybridCache().Services.BuildServiceProvider().GetRequiredService<HybridCache>();

    // Counts a caller only once HybridCache has returned its pending task, so the count proves the
    // caller is registered on the in-flight entry.
    private sealed class EntryCountingCache(HybridCache inner) : HybridCache
    {
        private int _entered;

        public int Entered => Volatile.Read(ref _entered);

        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key, TState state, Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default)
        {
            var pending = inner.GetOrCreateAsync(key, state, factory, options, tags, cancellationToken);
            Interlocked.Increment(ref _entered);
            return pending;
        }

        public override ValueTask SetAsync<T>(
            string key, T value, HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default) =>
            inner.SetAsync(key, value, options, tags, cancellationToken);

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            inner.RemoveAsync(key, cancellationToken);

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) =>
            inner.RemoveByTagAsync(tag, cancellationToken);
    }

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
    public async Task An_empty_jolpica_season_is_not_cached()
    {
        // A completed season without races is a fault upstream, so it must not outlast Jolpica's recovery in the cache.
        var network = new ScriptedHandler()
            .Enqueue((HttpStatusCode.OK, "jolpica/empty-season.json"))
            .Enqueue((HttpStatusCode.OK, "jolpica/results-2023-r18.json"));
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient(ApiNames.Jolpica).Returns(_ => new HttpClient(network, disposeHandler: false)
        {
            BaseAddress = new Uri("https://api.jolpi.ca/ergast/f1/"),
        });
        var jolpica = new JolpicaRaceResults(clients, Microsoft.Extensions.Options.Options.Create(new JolpicaOptions()));
        var cached = new CachedRaceResults(jolpica, ApiNames.Jolpica, NewCache(), Options);

        var failure = await Should.ThrowAsync<SourceUnavailableException>(
            () => cached.GetSeasonAsync(2023, TestContext.Current.CancellationToken));
        var season = await cached.GetSeasonAsync(2023, TestContext.Current.CancellationToken);

        failure.Detail.ShouldBe("empty season");
        season.Races.ShouldHaveSingleItem().Name.ShouldBe("United States Grand Prix");
        network.Calls.ShouldBe(2);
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
        var cache = new EntryCountingCache(NewCache());
        var cached = new CachedRaceResults(inner, "jolpica", cache, Options);

        var calls = Enumerable.Range(0, 10)
            .Select(_ => cached.GetSeasonAsync(2024, TestContext.Current.CancellationToken))
            .ToArray();
        cache.Entered.ShouldBe(10);
        calls.ShouldAllBe(call => !call.IsCompleted);
        gate.SetResult();
        await Task.WhenAll(calls);

        inner.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task A_missing_season_article_is_cached_as_a_hit()
    {
        const string Title = "2024 Formula One World Championship";
        var inner = Substitute.For<IArticleSource>();
        inner.GetPageAsync(2024, Title, Arg.Any<CancellationToken>()).Returns((Article?)null);
        var cached = new CachedArticles(inner, NewCache(), Options);

        (await cached.GetPageAsync(2024, Title, TestContext.Current.CancellationToken)).ShouldBeNull();
        (await cached.GetPageAsync(2024, Title, TestContext.Current.CancellationToken)).ShouldBeNull();

        await inner.Received(1).GetPageAsync(2024, Title, Arg.Any<CancellationToken>());
    }
}
