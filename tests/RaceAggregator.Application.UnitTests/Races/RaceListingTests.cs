using RaceAggregator.Application.Races;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Application.UnitTests.Races;

public class RaceListingTests
{
    private static readonly RacesRequest Season2024 =
        new(2024, null, null, null, null, null, new SortSpec(SortField.Date, Descending: false), 1, 25);

    /// <summary>A race won from pole, a fortnight after the previous round unless a start is given.</summary>
    private static RaceRecord Race(int round, string? winnerCode = "VER", DateTimeOffset? start = null)
    {
        var startsAt = start ?? new DateTimeOffset(2024, 3, 3, 15, 0, 0, TimeSpan.Zero).AddDays(14 * (round - 1));
        var winner = new Driver((winnerCode ?? "VER").ToLowerInvariant(), winnerCode, winnerCode ?? "VER");
        var race = new Race(2024, round, $"Round {round} Grand Prix", startsAt, null,
            new Circuit("Circuit", "Town", "Country", null), $"2024 Round {round} Grand Prix",
            [new RaceResult(winner, "Team", 1, "1", 1, Outcome.Finished, "Finished", 57)]);
        return new RaceRecord(race, RaceSummary.Of(race), new RaceWindow(startsAt, startsAt.AddHours(2)),
            null, null, [], null, null);
    }

    private static TrackMetrics Track(double? rainShare = null, int safetyCars = 0, int virtualSafetyCars = 0) =>
        new(rainShare, 0, 0, null, null, safetyCars, virtualSafetyCars, 0, []);

    /// <summary>Sets the value a sort key reads; null makes it missing.</summary>
    private static RaceRecord With(RaceRecord record, SortField field, double? value) => field switch
    {
        SortField.Rainfall => record with { Weather = value is null ? null : new WeatherSummary(null, value, null, null) },
        SortField.RainShare => record with { Track = Track(rainShare: value) },
        SortField.PlacesMoved => record with { Summary = record.Summary with { AveragePlacesMoved = value } },
        SortField.WinnerGrid => record with { Summary = record.Summary with { WinnerEffectiveGrid = (int?)value } },
        SortField.SafetyCarPeriods => record with { Track = value is null ? null : Track(safetyCars: (int)value) },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };

    private static RaceRecord WithRetirements(RaceRecord record, int retirements) =>
        record with { Summary = record.Summary with { Retirements = retirements } };

    private static int[] Rounds(IReadOnlyList<RaceRecord> records, RacesRequest request) =>
        [.. RaceListing.Build(records, request, rankedRounds: null, smallSampleBelow: 5).Items.Select(record => record.Race.Round)];

    [Fact]
    public void Dates_outside_the_season_give_an_empty_page()
    {
        var page = RaceListing.Build([Race(1), Race(2)], Season2024 with { From = new DateOnly(2025, 1, 1) }, null, 5);

        page.Items.ShouldBeEmpty();
        page.TotalItems.ShouldBe(0);
        page.TotalPages.ShouldBe(0);
    }

    [Fact]
    public void Single_day_filter_keeps_that_race()
    {
        // Las Vegas 2024 started at 22:00 on 22 November local time, which was 23 November in UTC.
        RaceRecord[] records =
        [
            Race(21, start: new DateTimeOffset(2024, 11, 3, 17, 0, 0, TimeSpan.Zero)),
            Race(22, start: new DateTimeOffset(2024, 11, 22, 22, 0, 0, TimeSpan.FromHours(-8))),
            Race(23, start: new DateTimeOffset(2024, 12, 1, 16, 0, 0, TimeSpan.Zero)),
        ];
        var utcDay = new DateOnly(2024, 11, 23);
        var localDay = new DateOnly(2024, 11, 22);

        Rounds(records, Season2024 with { From = utcDay, To = utcDay }).ShouldBe([22]);
        Rounds(records, Season2024 with { From = localDay, To = localDay }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(SortField.Rainfall)]
    [InlineData(SortField.RainShare)]
    [InlineData(SortField.PlacesMoved)]
    [InlineData(SortField.WinnerGrid)]
    [InlineData(SortField.SafetyCarPeriods)]
    public void Sorts_put_missing_values_last_both_ways(SortField field)
    {
        RaceRecord[] records = [With(Race(1), field, null), With(Race(2), field, 2), With(Race(3), field, 1)];

        Rounds(records, Season2024 with { Sort = new SortSpec(field, Descending: false) }).ShouldBe([3, 2, 1]);
        Rounds(records, Season2024 with { Sort = new SortSpec(field, Descending: true) }).ShouldBe([2, 3, 1]);
    }

    [Fact]
    public void Date_and_retirements_sort_both_ways()
    {
        RaceRecord[] records = [WithRetirements(Race(2), 0), WithRetirements(Race(3), 1), WithRetirements(Race(1), 2)];

        Rounds(records, Season2024).ShouldBe([1, 2, 3]);
        Rounds(records, Season2024 with { Sort = new SortSpec(SortField.Date, Descending: true) }).ShouldBe([3, 2, 1]);
        Rounds(records, Season2024 with { Sort = new SortSpec(SortField.Retirements, Descending: false) }).ShouldBe([2, 3, 1]);
        Rounds(records, Season2024 with { Sort = new SortSpec(SortField.Retirements, Descending: true) }).ShouldBe([1, 3, 2]);
    }

    [Fact]
    public void Ties_break_by_start()
    {
        // Three periods each, split differently, so sorting on either kind alone would not tie.
        RaceRecord[] records =
        [
            Race(3) with { Track = Track(safetyCars: 0, virtualSafetyCars: 3) },
            Race(1) with { Track = Track(safetyCars: 2, virtualSafetyCars: 1) },
            Race(2) with { Track = Track(safetyCars: 3, virtualSafetyCars: 0) },
        ];

        Rounds(records, Season2024 with { Sort = new SortSpec(SortField.SafetyCarPeriods, Descending: false) }).ShouldBe([1, 2, 3]);
        Rounds(records, Season2024 with { Sort = new SortSpec(SortField.SafetyCarPeriods, Descending: true) }).ShouldBe([1, 2, 3]);
    }

    [Fact]
    public void Page_past_the_end_is_empty_with_totals()
    {
        RaceRecord[] records = [Race(1), Race(2), Race(3)];

        var last = RaceListing.Build(records, Season2024 with { Page = 2, PageSize = 2 }, null, 5);
        var past = RaceListing.Build(records, Season2024 with { Page = 3, PageSize = 2 }, null, 5);
        var farPast = RaceListing.Build(records, Season2024 with { Page = int.MaxValue, PageSize = 50 }, null, 5);

        last.Items.Select(record => record.Race.Round).ShouldBe([3]);
        past.Items.ShouldBeEmpty();
        (past.Page, past.PageSize, past.TotalItems, past.TotalPages).ShouldBe((3, 2, 3, 2));
        farPast.Items.ShouldBeEmpty();
        farPast.TotalItems.ShouldBe(3);
    }

    [Fact]
    public void Winner_filter_skips_races_without_codes()
    {
        RaceRecord[] records = [Race(1, winnerCode: "VER"), Race(2, winnerCode: null), Race(3, winnerCode: "HAM")];

        Rounds(records, Season2024 with { Winner = "ver" }).ShouldBe([1]);
    }

    [Fact]
    public void Comparison_ignores_the_conditions_filter()
    {
        RaceRecord[] records =
        [
            Race(1) with { Conditions = new RaceConditions(WetDry.Wet, ConditionsBasis.TrackSensor, WetDry.Wet, null) },
            Race(2) with { Conditions = new RaceConditions(WetDry.Dry, ConditionsBasis.TrackSensor, WetDry.Dry, null) },
            Race(3) with { Conditions = new RaceConditions(WetDry.Dry, ConditionsBasis.TrackSensor, WetDry.Dry, null) },
        ];

        var page = RaceListing.Build(records, Season2024 with { Conditions = WetDry.Wet }, null, 5);

        page.Items.Select(record => record.Race.Round).ShouldBe([1]);
        (page.Comparison.Wet.Races + page.Comparison.Dry.Races).ShouldBe(3);
    }

    [Fact]
    public void Q_filter_applies_before_the_comparison()
    {
        RaceRecord[] records =
        [
            Race(1) with { Conditions = new RaceConditions(WetDry.Wet, ConditionsBasis.TrackSensor, WetDry.Wet, null) },
            Race(2) with { Conditions = new RaceConditions(WetDry.Dry, ConditionsBasis.TrackSensor, WetDry.Dry, null) },
            Race(3) with { Conditions = new RaceConditions(WetDry.Dry, ConditionsBasis.TrackSensor, WetDry.Dry, null) },
        ];

        var page = RaceListing.Build(records, Season2024 with { Term = "rain" }, rankedRounds: [3, 1], smallSampleBelow: 5);

        page.Items.Select(record => record.Race.Round).ShouldBe([1, 3]);
        (page.Comparison.Wet.Races, page.Comparison.Dry.Races).ShouldBe((1, 1));
    }
}
