using System.Diagnostics;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Races;

namespace RaceAggregator.Application.UnitTests.Seasons;

public class ArticlesEnricherTests
{
    private static readonly ArticlesSettings Settings = new(TimeSpan.FromSeconds(20));

    private readonly IArticleSource _articles = Substitute.For<IArticleSource>();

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
        return new ArticlePage(requested, title, new Article(title, $"About {title}.", $"https://en.wikipedia.org/wiki/{title}", null));
    }

    private static ArticlePage Missing(string requested) => new(requested, requested, null);

    private static EnrichmentContext Context(int? onlyRound, params Race[] races) => new(
        2024,
        onlyRound,
        Task.FromResult(new Sourced<Season>(new Season(2024, [.. races]), "jolpica", DataOrigin.Primary, null)),
        TestContext.Current.CancellationToken);

    private ArticlesEnricher Enricher(params ArticlePage[] pages)
    {
        _articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(new ArticleBatch([.. pages]));
        return new ArticlesEnricher(_articles, Settings);
    }

    private static Article? Applied(Enrichment enrichment, Race race)
    {
        var builder = new RaceRecordBuilder(race);
        if (enrichment.Contributions.TryGetValue(race.Round, out var contribute))
        {
            contribute(builder);
        }

        return builder.Article;
    }

    private static async Task<ArticleBatch> UntilCancelled(CancellationToken cancellation)
    {
        await Task.Delay(Timeout.Infinite, cancellation);
        throw new UnreachableException();
    }

    [Fact]
    public async Task Gives_each_race_the_page_its_title_resolves_to()
    {
        var bahrain = Race(1, "2024 Bahrain Grand Prix");
        var imola = Race(7, "2024 Emilia Romagna Grand Prix");
        var enricher = Enricher(Found("2024 Emilia Romagna Grand Prix", "2024 Emilia-Romagna Grand Prix"), Found("2024 Bahrain Grand Prix"));

        var enrichment = await enricher.EnrichAsync(Context(null, bahrain, imola), TestContext.Current.CancellationToken);

        Applied(enrichment, bahrain).ShouldNotBeNull().Title.ShouldBe("2024 Bahrain Grand Prix");
        Applied(enrichment, imola).ShouldNotBeNull().Title.ShouldBe("2024 Emilia-Romagna Grand Prix");
        enrichment.Status.ShouldBe(new SectionStatus("articles", "wikipedia", null, SectionState.Ok, null));
    }

    [Theory]
    [InlineData(1, "no article for 1 race")]
    [InlineData(2, "no article for 2 races")]
    public async Task Missing_articles_are_ok_with_a_count(int missing, string detail)
    {
        var races = new[] { Race(1, "2024 Bahrain Grand Prix"), Race(2, "2024 Atlantis Grand Prix"), Race(3, "2024 Lemuria Grand Prix") };
        var enricher = Enricher(
            Found("2024 Bahrain Grand Prix"),
            Missing("2024 Atlantis Grand Prix"),
            missing == 2 ? Missing("2024 Lemuria Grand Prix") : Found("2024 Lemuria Grand Prix"));

        var enrichment = await enricher.EnrichAsync(Context(null, races), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(new SectionStatus("articles", "wikipedia", null, SectionState.Ok, detail));
        enrichment.Contributions.Count.ShouldBe(3 - missing);
    }

    [Fact]
    public async Task Only_round_still_requests_the_whole_season()
    {
        var races = new[] { Race(1, "2024 Bahrain Grand Prix"), Race(2, "2024 Saudi Arabian Grand Prix") };
        var enricher = Enricher(Found("2024 Bahrain Grand Prix"), Found("2024 Saudi Arabian Grand Prix"));

        var enrichment = await enricher.EnrichAsync(Context(2, races), TestContext.Current.CancellationToken);

        enrichment.Contributions.Keys.ShouldBe([2]);
        await _articles.Received(1).GetPagesAsync(
            2024,
            Arg.Is<IReadOnlyList<string>>(titles => titles.SequenceEqual(new[] { "2024 Bahrain Grand Prix", "2024 Saudi Arabian Grand Prix" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Failure_makes_the_section_unavailable()
    {
        _articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(
            Task.FromException<ArticleBatch>(new SourceUnavailableException("wikipedia", SourceFailure.RateLimited)));
        var enricher = new ArticlesEnricher(_articles, Settings);

        var enrichment = await enricher.EnrichAsync(Context(null, Race(1, "2024 Bahrain Grand Prix")), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(new SectionStatus("articles", "wikipedia", null, SectionState.Unavailable, "rate limited"));
        enrichment.Contributions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Expired_time_limit_makes_the_section_a_timeout()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => UntilCancelled(call.ArgAt<CancellationToken>(2)));
        var enricher = new ArticlesEnricher(_articles, Settings);

        var enriching = enricher.EnrichAsync(Context(null, Race(1, "2024 Bahrain Grand Prix")), limit.Token);
        await limit.CancelAsync();

        (await enriching).Status.ShouldBe(new SectionStatus("articles", "wikipedia", null, SectionState.Unavailable, "timeout"));
    }

    [Fact]
    public async Task Client_abort_is_not_caught()
    {
        using var client = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => UntilCancelled(call.ArgAt<CancellationToken>(2)));
        var enricher = new ArticlesEnricher(_articles, Settings);
        var context = Context(null, Race(1, "2024 Bahrain Grand Prix")) with { RequestAborted = client.Token };

        // The loader links the request's token into the enricher's.
        var enriching = enricher.EnrichAsync(context, client.Token);
        await client.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => enriching);
    }
}
