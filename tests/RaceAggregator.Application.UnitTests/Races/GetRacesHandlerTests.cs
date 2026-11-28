using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Races;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Application.UnitTests.Races;

public class GetRacesHandlerTests
{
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
        var handler = new GetRacesHandler(loader, time, new RacesSettings(MinSeason: 2007, SmallSampleBelow: 5));
        var query = new GetRacesQuery(2026, null, null, null, null, null, null, null, null);

        var lastSecondOfTheYear = await handler.HandleAsync(query, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(1));
        var newYear = await handler.HandleAsync(query, TestContext.Current.CancellationToken);

        lastSecondOfTheYear.ShouldBeOfType<GetRacesResult.Invalid>().Errors.Keys.ShouldBe(["season"]);
        newYear.ShouldBeOfType<GetRacesResult.Ok>().Season.ShouldBe(2026);
        await primary.Received(1).GetSeasonAsync(2026, Arg.Any<CancellationToken>());
    }
}
