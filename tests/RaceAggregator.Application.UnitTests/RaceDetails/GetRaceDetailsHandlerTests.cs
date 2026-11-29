using System.Collections.Immutable;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.RaceDetails;
using RaceAggregator.Application.Races;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Weather;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Application.UnitTests.RaceDetails;

public class GetRaceDetailsHandlerTests
{
    private static readonly FallbackSettings Providers = new("jolpica", "Jolpica", "openf1", "OpenF1", 2023);

    private static readonly AssemblySettings Assembly =
        new(new WindowSettings(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(120)), new ConditionsThresholds());

    private readonly IRaceResultsSource _primary = Substitute.For<IRaceResultsSource>();
    private readonly IWeatherSource _weather = Substitute.For<IWeatherSource>();
    private readonly IArticleSource _articles = Substitute.For<IArticleSource>();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero));

    private static Race Race(int round) => new(
        2024,
        round,
        $"Round {round} Grand Prix",
        new DateTimeOffset(2024, 3, 2, 15, 0, 0, TimeSpan.Zero).AddDays(7 * round),
        null,
        new Circuit("Circuit", "Town", "Country", new GeoPoint(1, 2)),
        $"2024 Round {round} Grand Prix",
        []);

    private GetRaceDetailsHandler Handler(params Race[] races)
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(new Season(2024, [.. races]));
        _weather.GetHourlyAsync(Arg.Any<GeoPoint>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(ImmutableArray<HourlyReading>.Empty);
        _articles.GetPagesAsync(2024, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ArticleBatch([]));
        var loader = new SeasonLoader(
            new FallbackRaceResults(_primary, Substitute.For<IRaceResultsSource>(), Providers),
            [
                new WeatherEnricher(_weather, new WeatherSettings(4, TimeSpan.FromSeconds(20))),
                new ArticlesEnricher(_articles, new ArticlesSettings(TimeSpan.FromSeconds(20))),
            ],
            Assembly,
            _time,
            NullLogger<SeasonLoader>.Instance);
        return new GetRaceDetailsHandler(loader, _time, new RacesSettings(MinSeason: 2007, SmallSampleBelow: 5));
    }

    [Fact]
    public async Task Unknown_round_is_not_found()
    {
        var handler = Handler(Race(1), Race(2));

        var result = await handler.HandleAsync(2024, 9, TestContext.Current.CancellationToken);

        result.ShouldBe(new GetRaceDetailsResult.NotFound(2024, 9));
    }

    [Fact]
    public async Task Round_31_is_invalid()
    {
        var handler = Handler(Race(1));

        var result = await handler.HandleAsync(2024, 31, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<GetRaceDetailsResult.Invalid>().Errors.Keys.ShouldBe(["round"]);
        await _primary.DidNotReceive().GetSeasonAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Round_below_1_is_invalid(int round)
    {
        var handler = Handler(Race(1));

        var result = await handler.HandleAsync(2024, round, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<GetRaceDetailsResult.Invalid>().Errors.Keys.ShouldBe(["round"]);
    }

    [Theory]
    [InlineData(2006)]
    [InlineData(2026)]
    public async Task Season_outside_the_completed_range_is_invalid_with_the_lists_message(int season)
    {
        var handler = Handler(Race(1));

        var result = await handler.HandleAsync(season, 1, TestContext.Current.CancellationToken);

        var errors = result.ShouldBeOfType<GetRaceDetailsResult.Invalid>().Errors;
        errors.Keys.ShouldBe(["season"]);
        errors["season"].ShouldBe(["season must be between 2007 and 2025."]);
        await _primary.DidNotReceive().GetSeasonAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Detail_uses_one_weather_call_and_the_season_page_batch()
    {
        var handler = Handler(Race(1), Race(2), Race(3));

        var result = await handler.HandleAsync(2024, 2, TestContext.Current.CancellationToken);

        var ok = result.ShouldBeOfType<GetRaceDetailsResult.Ok>();
        ok.Record.Race.Round.ShouldBe(2);
        ok.Sources.Select(source => source.Section).ShouldBe(["races", "weather", "articles"]);
        await _weather.Received(1)
            .GetHourlyAsync(Arg.Any<GeoPoint>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
        await _articles.Received(1).GetPagesAsync(
            2024,
            Arg.Is<IReadOnlyList<string>>(titles => titles.SequenceEqual(
                new[] { "2024 Round 1 Grand Prix", "2024 Round 2 Grand Prix", "2024 Round 3 Grand Prix" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Both_providers_failing_is_a_results_failure()
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Season>(new SourceUnavailableException("jolpica", SourceFailure.ProviderError)));
        var fallback = Substitute.For<IRaceResultsSource>();
        fallback.GetSeasonAsync(2024, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Season>(new SourceUnavailableException("openf1", SourceFailure.ProviderError)));
        var loader = new SeasonLoader(
            new FallbackRaceResults(_primary, fallback, Providers), [], Assembly, _time, NullLogger<SeasonLoader>.Instance);
        var handler = new GetRaceDetailsHandler(loader, _time, new RacesSettings(MinSeason: 2007, SmallSampleBelow: 5));

        var result = await handler.HandleAsync(2024, 1, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<GetRaceDetailsResult.ResultsFailed>();
    }
}
