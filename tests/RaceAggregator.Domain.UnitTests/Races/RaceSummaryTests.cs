using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.UnitTests.TestData;

namespace RaceAggregator.Domain.UnitTests.Races;

public class RaceSummaryTests
{
    [Fact]
    public void Sao_Paulo_2024_summary()
    {
        var s = RaceSummary.Of(TestRaces.SaoPaulo2024());
        s.Winner!.Driver.Code.ShouldBe("VER");
        s.WinnerEffectiveGrid.ShouldBe(17);
        s.FirstOnGrid!.Driver.Code.ShouldBe("NOR");
        s.BiggestGain!.Gained.ShouldBe(16);
        s.Retirements.ShouldBe(2);
    }

    [Fact]
    public void Pit_lane_start_counts_behind_every_starter()
    {
        var results = Enumerable.Range(1, 18).Select(i => TestRaces.Result($"D{i:00}", i, i)).ToList();
        results.Add(TestRaces.Result("DNS", null, 0, Outcome.DidNotStart));
        var pit = TestRaces.Result("PIT", 19, 0);
        results.Add(pit);
        var race = TestRaces.Race([.. results]);

        results.Count.ShouldBe(20);
        RaceSummary.EffectiveGrid(pit, race).ShouldBe(19);
    }

    [Fact]
    public void Grid_zero_non_starter_has_no_effective_grid()
    {
        var dns = TestRaces.Result("DNS", null, 0, Outcome.DidNotStart);
        var race = TestRaces.Race(TestRaces.Result("AAA", 1, 1), dns);

        RaceSummary.EffectiveGrid(dns, race).ShouldBeNull();
    }

    [Fact]
    public void First_on_grid_skips_a_non_starter_on_grid_one()
    {
        var race = TestRaces.Race(
            TestRaces.Result("LEC", null, 1, Outcome.DidNotStart),
            TestRaces.Result("VER", 1, 2),
            TestRaces.Result("HAM", 2, 3));

        RaceSummary.Of(race).FirstOnGrid!.Driver.Code.ShouldBe("VER");
    }

    [Fact]
    public void No_finishers_gives_null_average()
    {
        var race = TestRaces.Race(
            TestRaces.Result("AAA", null, 1, Outcome.Retired),
            TestRaces.Result("BBB", null, 2, Outcome.Retired));

        var s = RaceSummary.Of(race);
        s.AveragePlacesMoved.ShouldBeNull();
        s.BiggestGain.ShouldBeNull();
        s.Winner.ShouldBeNull();
        s.WinnerEffectiveGrid.ShouldBeNull();
    }

    [Fact]
    public void Average_is_the_unrounded_mean_of_absolute_places_moved()
    {
        var race = TestRaces.Race(
            TestRaces.Result("AAA", 1, 3),   // +2
            TestRaces.Result("BBB", 2, 1),   // -1
            TestRaces.Result("CCC", 3, 2));  // -1

        RaceSummary.Of(race).AveragePlacesMoved.ShouldBe(4.0 / 3);
    }

    [Fact]
    public void Biggest_gain_tie_goes_to_the_better_position()
    {
        var race = TestRaces.Race(
            TestRaces.Result("AAA", 3, 5),   // +2
            TestRaces.Result("BBB", 2, 4),   // +2
            TestRaces.Result("CCC", 1, 1));

        RaceSummary.Of(race).BiggestGain!.Result.Driver.Code.ShouldBe("BBB");
    }

    [Fact]
    public void Retirements_count_classified_retirees()
    {
        var race = TestRaces.Race(
            TestRaces.Result("AAA", 1, 1),
            TestRaces.Result("MAG", 17, 15, Outcome.Retired, status: "Withdrew", laps: 55),
            TestRaces.Result("BBB", null, 2, Outcome.Retired));

        RaceSummary.Of(race).Retirements.ShouldBe(2);
    }
}
