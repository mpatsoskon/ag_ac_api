using RaceAggregator.Domain.Comparison;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.UnitTests.TestData;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.UnitTests.Comparison;

public class WetVsDryCalculatorTests
{
    private static ComparisonInput Race(
        WetDry? value, double? placesMoved = 2, int retirements = 1, bool? wonFromFirst = false, int? winnerGrid = 3, int? safetyCars = 1) =>
        new(value is null ? null : new RaceConditions(value.Value, ConditionsBasis.TrackSensor, value, null),
            placesMoved, retirements, wonFromFirst, winnerGrid, safetyCars);

    [Fact]
    public void Splits_wet_and_dry_and_counts_races_without_conditions()
    {
        var result = WetVsDryCalculator.Compute(
        [
            Race(WetDry.Wet, placesMoved: 4, retirements: 3, wonFromFirst: false, winnerGrid: 7, safetyCars: 2),
            Race(WetDry.Wet, placesMoved: 2, retirements: 1, wonFromFirst: false, winnerGrid: 3, safetyCars: 0),
            Race(WetDry.Dry, placesMoved: 1, retirements: 0, wonFromFirst: true, winnerGrid: 1, safetyCars: 0),
            Race(WetDry.Dry, placesMoved: 3, retirements: 2, wonFromFirst: false, winnerGrid: 4, safetyCars: 1),
            Race(WetDry.Dry, placesMoved: 2, retirements: 1, wonFromFirst: true, winnerGrid: 1, safetyCars: 2),
            Race(null),
        ], smallSampleBelow: 3);

        result.RacesWithoutConditions.ShouldBe(1);
        result.Wet.ShouldBe(new GroupStats(2, 3, 2, 0, 5, 1, 2, SmallSample: true));
        result.Dry.Races.ShouldBe(3);
        result.Dry.AveragePlacesMoved.ShouldBe(2);
        result.Dry.AverageRetirements.ShouldBe(1);
        result.Dry.FirstOnGridWinRate.ShouldBe(2.0 / 3);
        result.Dry.AverageWinnerGrid.ShouldBe(2);
        result.Dry.AverageSafetyCarPeriods.ShouldBe(1);
        result.Dry.RacesWithTrackData.ShouldBe(3);
        result.Dry.SmallSample.ShouldBeFalse();
    }

    [Fact]
    public void Empty_group_has_null_averages_and_is_a_small_sample()
    {
        var result = WetVsDryCalculator.Compute([Race(WetDry.Dry)], smallSampleBelow: 5);

        result.Wet.ShouldBe(new GroupStats(0, null, null, null, null, null, 0, SmallSample: true));
    }

    [Fact]
    public void Safety_car_average_uses_races_with_track_data_only()
    {
        var result = WetVsDryCalculator.Compute(
        [
            Race(WetDry.Wet, safetyCars: 3),
            Race(WetDry.Wet, safetyCars: null),
            Race(WetDry.Wet, safetyCars: 1),
        ], smallSampleBelow: 5);

        result.Wet.AverageSafetyCarPeriods.ShouldBe(2);
        result.Wet.RacesWithTrackData.ShouldBe(2);
        result.Wet.Races.ShouldBe(3);
    }

    [Fact]
    public void Three_wet_races_are_a_small_sample_at_five()
    {
        var result = WetVsDryCalculator.Compute(
            [Race(WetDry.Wet), Race(WetDry.Wet), Race(WetDry.Wet)], smallSampleBelow: 5);

        result.Wet.SmallSample.ShouldBeTrue();
    }

    [Fact]
    public void Races_missing_a_value_are_left_out_of_that_average()
    {
        var result = WetVsDryCalculator.Compute(
        [
            Race(WetDry.Dry, placesMoved: null, wonFromFirst: null, winnerGrid: null, retirements: 4),
            Race(WetDry.Dry, placesMoved: 6, wonFromFirst: true, winnerGrid: 2, retirements: 2),
        ], smallSampleBelow: 5);

        result.Dry.AveragePlacesMoved.ShouldBe(6);
        result.Dry.FirstOnGridWinRate.ShouldBe(1);
        result.Dry.AverageWinnerGrid.ShouldBe(2);
        result.Dry.AverageRetirements.ShouldBe(3);
    }

    [Fact]
    public void Empty_input()
    {
        var result = WetVsDryCalculator.Compute([], smallSampleBelow: 5);

        result.RacesWithoutConditions.ShouldBe(0);
        result.Wet.Races.ShouldBe(0);
        result.Dry.Races.ShouldBe(0);
        result.Dry.AveragePlacesMoved.ShouldBeNull();
        result.Dry.SmallSample.ShouldBeTrue();
    }

    private static RaceRecord Record(Race race, TrackMetrics? track) =>
        new(race, RaceSummary.Of(race), new RaceWindow(race.ScheduledStart, race.ScheduledStart.AddHours(2)),
            track, null, [], null, null);

    [Fact]
    public void Input_maps_the_record_by_driver_identity_and_adds_the_safety_car_kinds()
    {
        var race = TestRaces.Race(TestRaces.Result("VER", 1, 1), TestRaces.Result("NOR", 2, 2));
        var track = new TrackMetrics(null, 0, 0, null, null, 2, 1, 0, []);

        var input = ComparisonInput.From(Record(race, track));

        input.WonFromFirstOnGrid.ShouldBe(true);
        input.WinnerGrid.ShouldBe(1);
        input.SafetyCarPeriods.ShouldBe(3);
        ComparisonInput.From(Record(race, null)).SafetyCarPeriods.ShouldBeNull();
    }

    [Fact]
    public void Input_has_no_first_on_grid_result_without_a_winner()
    {
        var race = TestRaces.Race(TestRaces.Result("VER", null, 1, Outcome.Retired));

        ComparisonInput.From(Record(race, null)).WonFromFirstOnGrid.ShouldBeNull();
    }
}
