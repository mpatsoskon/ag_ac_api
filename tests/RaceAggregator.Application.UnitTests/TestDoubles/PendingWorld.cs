using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Races;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Application.UnitTests.TestDoubles;

/// <summary>
/// A season load whose outside calls each block until the test releases them: <c>races</c> (the primary results
/// source), <c>fallback</c>, and one call per fake enricher. <c>early</c> makes its call before awaiting the races;
/// <c>slow</c> and <c>quick</c> make theirs after the races arrive. Every fake appends its section to the article
/// title of each race it contributes to, so a record shows which contributions reached it, in order.
/// The handler's Wikipedia calls, <c>season-article</c> and <c>search</c>, block the same way but ignore
/// cancellation until released, like cleanup that outlasts the client, so a test can see the handler wait for them.
/// </summary>
public sealed class PendingWorld
{
    private static readonly FallbackSettings Providers = new("jolpica", "Jolpica", "openf1", "OpenF1", 2023);

    private static readonly AssemblySettings Assembly =
        new(new WindowSettings(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(120)), new ConditionsThresholds());

    private readonly Dictionary<string, PendingCall> _calls =
        new[] { "races", "fallback", "early", "slow", "quick", "season-article", "search" }
            .ToDictionary(name => name, _ => new PendingCall());

    private readonly ConcurrentQueue<string> _completedCalls = new();
    private readonly ConcurrentQueue<Task<Enrichment>> _enricherTasks = new();
    private readonly ConcurrentQueue<CancellationToken> _enricherTokens = new();
    private readonly ConcurrentQueue<AppliedContribution> _appliedContributions = new();
    private readonly ConcurrentQueue<CancellationToken> _articleTokens = new();
    private readonly IRaceResultsSource _primary = Substitute.For<IRaceResultsSource>();
    private readonly IRaceResultsSource _fallback = Substitute.For<IRaceResultsSource>();
    private readonly IArticleSource _articles = Substitute.For<IArticleSource>();

    // The handler's clock only decides which seasons are complete.
    private readonly FakeTimeProvider _today = new(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero));
    private readonly TimeProvider _time;
    private readonly TimeSpan _enricherLimit;

    public PendingWorld(TimeProvider? time = null, TimeSpan? enricherLimit = null)
    {
        _time = time ?? new FakeTimeProvider();
        _enricherLimit = enricherLimit ?? TimeSpan.FromSeconds(30);
        _primary.GetSeasonAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => SeasonAsync("races", call.ArgAt<int>(0), call.ArgAt<CancellationToken>(1)));
        _fallback.GetSeasonAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => SeasonAsync("fallback", call.ArgAt<int>(0), call.ArgAt<CancellationToken>(1)));
        _articles.GetSeasonArticleAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => SeasonArticleAsync(call.ArgAt<int>(0), call.ArgAt<CancellationToken>(1)));
        _articles.SearchSeasonRacesAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => SearchAsync(call.ArgAt<CancellationToken>(2)));
    }

    public FakeLogger<SeasonLoader> Log { get; } = new();

    public IEnumerable<string> CompletedCalls => _completedCalls;

    public IReadOnlyList<Task<Enrichment>> EnricherTasks => [.. _enricherTasks];

    public bool EnricherTokensCancelled =>
        !_enricherTokens.IsEmpty && _enricherTokens.All(token => token.IsCancellationRequested);

    public IEnumerable<AppliedContribution> AppliedContributions => _appliedContributions;

    public bool ArticleTokensCancelled =>
        !_articleTokens.IsEmpty && _articleTokens.All(token => token.IsCancellationRequested);

    /// <summary>A loader over this world's results, with the fake enrichers followed by any extra ones.</summary>
    public SeasonLoader Loader(params IRaceEnricher[] extra) =>
        new(
            new FallbackRaceResults(_primary, _fallback, Providers),
            [
                new FakeEnricher(this, "early", callsBeforeTheRaces: true),
                new FakeEnricher(this, "slow", callsBeforeTheRaces: false),
                new FakeEnricher(this, "quick", callsBeforeTheRaces: false),
                .. extra,
            ],
            Assembly,
            _time,
            Log);

    /// <summary>A handler over <see cref="Loader"/> and this world's Wikipedia calls.</summary>
    public GetRacesHandler Handler() => new(Loader(), _articles, _today, new RacesSettings(MinSeason: 2007, SmallSampleBelow: 5));

    // Times out, so a call that never starts fails the test instead of hanging it.
    public Task WhenStarted(params string[] calls) =>
        Task.WhenAll(calls.Select(call => _calls[call].Started.Task))
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    public void Release(string call) => _calls[call].Gate.TrySetResult();

    public void ReleaseAll()
    {
        foreach (var call in _calls.Values)
        {
            call.Gate.TrySetResult();
        }
    }

    public void Fail(string call, Exception error) => _calls[call].Gate.TrySetException(error);

    private async Task CallAsync(string name, CancellationToken ct)
    {
        var call = _calls[name];
        call.Started.TrySetResult();
        await call.Gate.Task.WaitAsync(ct);
        _completedCalls.Enqueue(name);
    }

    private async Task LingerAsync(string name, CancellationToken ct)
    {
        _articleTokens.Enqueue(ct);
        var call = _calls[name];
        call.Started.TrySetResult();
        await call.Gate.Task;
        ct.ThrowIfCancellationRequested();
        _completedCalls.Enqueue(name);
    }

    private async Task<Article?> SeasonArticleAsync(int season, CancellationToken ct)
    {
        await LingerAsync("season-article", ct);
        return new Article(ArticleTitles.SeasonArticle(season), null, "https://example.org", null);
    }

    private async Task<ImmutableArray<string>> SearchAsync(CancellationToken ct)
    {
        await LingerAsync("search", ct);
        return [];
    }

    private async Task<Season> SeasonAsync(string call, int year, CancellationToken ct)
    {
        await CallAsync(call, ct);
        return new Season(year, [.. Enumerable.Range(1, 3).Select(round => new Race(
            year,
            round,
            $"Round {round} Grand Prix",
            new DateTimeOffset(year, 3, 1, 15, 0, 0, TimeSpan.Zero).AddDays(14 * round),
            null,
            new Circuit("Circuit", "Town", "Country", null),
            $"{year} Round {round} Grand Prix",
            []))]);
    }

    private void Contribute(string section, RaceRecordBuilder builder)
    {
        _appliedContributions.Enqueue(
            new AppliedContribution(section, builder.Race.Round, _enricherTasks.All(task => task.IsCompleted)));
        builder.Article = new Article($"{builder.Article?.Title} {section}".TrimStart(), null, "https://example.org", null);
    }

    public sealed record AppliedContribution(string Section, int Round, bool EveryEnricherFinished);

    private sealed class PendingCall
    {
        public TaskCompletionSource Started { get; } = new();

        public TaskCompletionSource Gate { get; } = new();
    }

    private sealed class FakeEnricher(PendingWorld world, string section, bool callsBeforeTheRaces) : IRaceEnricher
    {
        public string Section => section;

        public string Provider => "fake";

        public TimeSpan TimeLimit => world._enricherLimit;

        public Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation)
        {
            world._enricherTokens.Enqueue(cancellation);
            var enrichment = EnrichAfterCallAsync(context, cancellation);
            world._enricherTasks.Enqueue(enrichment);
            return enrichment;
        }

        private async Task<Enrichment> EnrichAfterCallAsync(EnrichmentContext context, CancellationToken cancellation)
        {
            if (callsBeforeTheRaces)
            {
                await world.CallAsync(section, cancellation);
            }

            var races = await context.Races;
            if (!callsBeforeTheRaces)
            {
                await world.CallAsync(section, cancellation);
            }

            // Claims an origin, so the tests can see the loader clear it.
            return new Enrichment(
                new SectionStatus(section, Provider, DataOrigin.Primary, SectionState.Ok, null),
                races.Value.Races.ToDictionary(
                    race => race.Round,
                    _ => (Action<RaceRecordBuilder>)(builder => world.Contribute(section, builder))));
        }
    }
}
