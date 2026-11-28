using RaceAggregator.Api.Contracts;
using RaceAggregator.Domain.Comparison;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class RacesContractsTests
{
    [Fact]
    public void Group_statistics_are_rounded_to_two_decimals()
    {
        var stats = new GroupStats(
            Races: 3,
            AveragePlacesMoved: 2.0 / 3,
            AverageRetirements: 10.0 / 3,
            FirstOnGridWinRate: 1.0 / 3,
            AverageWinnerGrid: 7.125,
            AverageSafetyCarPeriods: 8.0 / 3,
            RacesWithTrackData: 3,
            SmallSample: true);

        var response = GroupStatsResponse.From(stats);

        response.AveragePlacesMoved.ShouldBe(0.67);
        response.AverageRetirements.ShouldBe(3.33);
        response.FirstOnGridWinRate.ShouldBe(0.33);
        response.AverageWinnerGrid.ShouldBe(7.13);
        response.AverageSafetyCarPeriods.ShouldBe(2.67);
        (response.Races, response.RacesWithTrackData, response.SmallSample).ShouldBe((3, 3, true));
    }
}
