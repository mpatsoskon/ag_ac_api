using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Races;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Application.UnitTests.TestDoubles;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Application.UnitTests.Races;

public class GetRacesHandlerTests
{
    private static readonly FallbackSettings Providers = new("jolpica", "Jolpica", "openf1", "OpenF1", 2023);

    private static readonly AssemblySettings Assembly =
        new(new WindowSettings(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(120)), new ConditionsThresholds());

    private static readonly GetRacesQuery Season2024 = new(2024, null, null, null, null, null, null, null, null);

    private static Race Race(int round, string articleTitle) => new(
        2024,
        round,
        $"Round {round} Grand Prix",
        new DateTimeOffset(2024, 3, 2, 15, 0, 0, TimeSpan.Zero).AddDays(7 * round),
        null,
        new Circuit("Circuit", "Town", "Country", null),
        articleTitle,
        []);

    private static ArticlePage Found(string requested, string? resolved = null)
    {
        var title = resolved ?? requested;
        return new ArticlePage(requested, title, new Article(title, null, $"https://en.wikipedia.org/wiki/{title}", null));
    }

    /// <summary>A handler whose season has these races, with the articles enricher as its only enricher.</summary>
    private static GetRacesHandler Handler(IArticleSource articles, params Race[] races)
    {
        var primary = Substitute.For<IRaceResultsSource>();
        primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(new Season(2024, [.. races]));
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero));
        var loader = new SeasonLoader(
            new FallbackRaceResults(primary, Substitute.For<IRaceResultsSource>(), Providers),
            [new ArticlesEnricher(articles, new ArticlesSettings(TimeSpan.FromSeconds(20)))],
            Assembly,
            time,
            NullLogger<SeasonLoader>.Instance);
        return new GetRacesHandler(loader, articles, time, new RacesSettings(MinSeason: 2007, SmallSampleBelow: 5));
    }

    [Fact]
    public async Task Season_becomes_valid_at_midnight_UTC_on_1_January()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero));
        // It is already 1 January in this zone, so a handler reading local time would accept 2026 too early.
        time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+14", TimeSpan.FromHours(14), "UTC+14", "UTC+14"));
        var primary = Substitute.For<IRaceResultsSource>();
        primary.GetSeasonAsync(2026, Arg.Any<CancellationToken>()).Returns(Task.FromResult(new Season(2026,
        [
            new Race(2026, 1, "Round 1 Grand Prix", new DateTimeOffset(2026, 3, 8, 15, 0, 0, TimeSpan.Zero), null,
                new Circuit("Circuit", "Town", "Country", null), "2026 Round 1 Grand Prix", []),
        ])));
        var loader = new SeasonLoader(
            new FallbackRaceResults(primary, Substitute.For<IRaceResultsSource>(),
                new FallbackSettings("jolpica", "Jolpica", "openf1", "OpenF1", 2023)),
            [],
            new AssemblySettings(new WindowSettings(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(120)), new ConditionsThresholds()),
            time,
            NullLogger<SeasonLoader>.Instance);
        var handler = new GetRacesHandler(
            loader, Substitute.For<IArticleSource>(), time, new RacesSettings(MinSeason: 2007, SmallSampleBelow: 5));
        var query = new GetRacesQuery(2026, null, null, null, null, null, null, null, null);

        var lastSecondOfTheYear = await handler.HandleAsync(query, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(1));
        var newYear = await handler.HandleAsync(query, TestContext.Current.CancellationToken);

        lastSecondOfTheYear.ShouldBeOfType<GetRacesResult.Invalid>().Errors.Keys.ShouldBe(["season"]);
        newYear.ShouldBeOfType<GetRacesResult.Ok>().Season.ShouldBe(2026);
        await primary.Received(1).GetSeasonAsync(2026, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Season_article_and_search_start_with_the_races()
    {
        var world = new PendingWorld();

        var handling = world.Handler().HandleAsync(Season2024 with { Q = "rain" }, TestContext.Current.CancellationToken);

        // early stands in for the track enricher, which calls OpenF1 before the races arrive.
        await world.WhenStarted("races", "early", "season-article", "search");
        world.CompletedCalls.ShouldBeEmpty();
        world.ReleaseAll();
        var ok = (await handling).ShouldBeOfType<GetRacesResult.Ok>();
        ok.SeasonArticle.ShouldNotBeNull().Title.ShouldBe("2024 Formula One World Championship");
        ok.Sources[^1].ShouldBe(new SectionStatus("search", "wikipedia", null, SectionState.Ok, null));
    }

    [Fact]
    public async Task Results_failure_cancels_and_awaits_the_wikipedia_calls()
    {
        var world = new PendingWorld();
        var handling = world.Handler().HandleAsync(Season2024 with { Q = "rain" }, TestContext.Current.CancellationToken);
        await world.WhenStarted("races", "season-article", "search");

        world.Fail("races", new SourceUnavailableException("jolpica", SourceFailure.ProviderError));
        world.Fail("fallback", new SourceUnavailableException("openf1", SourceFailure.LiveSessionLockout));
        await Task.WhenAny(handling, Task.Delay(50, TestContext.Current.CancellationToken));
        handling.IsCompleted.ShouldBeFalse();

        world.Release("season-article");
        world.Release("search");
        (await handling).ShouldBeOfType<GetRacesResult.ResultsFailed>();
        world.ArticleTokensCancelled.ShouldBeTrue();
    }

    [Fact]
    public async Task Client_abort_escapes_once_the_wikipedia_calls_end()
    {
        using var client = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var world = new PendingWorld();
        var handling = world.Handler().HandleAsync(Season2024 with { Q = "rain" }, client.Token);
        await world.WhenStarted("races", "season-article", "search");

        await client.CancelAsync();
        await Task.WhenAny(handling, Task.Delay(50, TestContext.Current.CancellationToken));
        handling.IsCompleted.ShouldBeFalse();

        world.Release("season-article");
        world.Release("search");
        await Should.ThrowAsync<OperationCanceledException>(handling);
    }

    [Fact]
    public async Task Client_abort_builds_no_response_even_when_every_call_has_finished()
    {
        using var client = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await client.CancelAsync();
        // Every call answers at once, as from the cache, so none of them observes the cancelled token.
        var articles = Substitute.For<IArticleSource>();
        articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ArticleBatch([Found("2024 Bahrain Grand Prix")]));
        articles.GetPageAsync(2024, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((Article?)null);

        await Should.ThrowAsync<OperationCanceledException>(
            Handler(articles, Race(1, "2024 Bahrain Grand Prix")).HandleAsync(Season2024, client.Token));
    }

    [Fact]
    public async Task Season_article_failure_is_partial()
    {
        var articles = Substitute.For<IArticleSource>();
        articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ArticleBatch([Found("2024 Bahrain Grand Prix")]));
        articles.GetPageAsync(2024, "2024 Formula One World Championship", Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Article?>(new SourceUnavailableException("wikipedia", SourceFailure.Timeout)));

        var result = await Handler(articles, Race(1, "2024 Bahrain Grand Prix"))
            .HandleAsync(Season2024, TestContext.Current.CancellationToken);

        var ok = result.ShouldBeOfType<GetRacesResult.Ok>();
        ok.SeasonArticle.ShouldBeNull();
        ok.Sources.Single(source => source.Section == "articles")
            .ShouldBe(new SectionStatus("articles", "wikipedia", null, SectionState.Partial, "season article unavailable"));
        ok.Page.Items.ShouldHaveSingleItem().Article.ShouldNotBeNull();
    }

    [Fact]
    public async Task Relevance_sort_follows_search_rank()
    {
        // Jolpica's Imola title has no hyphen; the search hit is the page that title redirects to.
        var articles = Substitute.For<IArticleSource>();
        articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(new ArticleBatch(
        [
            Found("2024 Bahrain Grand Prix"),
            Found("2024 Emilia Romagna Grand Prix", "2024 Emilia-Romagna Grand Prix"),
            Found("2024 São Paulo Grand Prix"),
        ]));
        articles.SearchSeasonRacesAsync(2024, "rain", Arg.Any<CancellationToken>())
            .Returns(["2024 São Paulo Grand Prix", "2023 Emilia-Romagna Grand Prix", "2024 Emilia-Romagna Grand Prix"]);
        var handler = Handler(
            articles,
            Race(1, "2024 Bahrain Grand Prix"),
            Race(7, "2024 Emilia Romagna Grand Prix"),
            Race(21, "2024 São Paulo Grand Prix"));

        var result = await handler.HandleAsync(Season2024 with { Q = "Rain", Sort = "relevance" }, TestContext.Current.CancellationToken);

        var ok = result.ShouldBeOfType<GetRacesResult.Ok>();
        ok.Page.Items.Select(record => record.Race.Round).ShouldBe([21, 7]);
        ok.Sources.Select(source => source.Section).ShouldBe(["races", "articles", "search"]);
    }
}
