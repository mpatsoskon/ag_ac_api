using System.Collections.Immutable;
using System.ComponentModel;

namespace RaceAggregator.Domain.Races;

[ImmutableObject(true)]
public sealed record RaceSummary(
    RaceResult? Winner,
    int? WinnerEffectiveGrid,
    RaceResult? FirstOnGrid,
    PlacesGained? BiggestGain,
    ImmutableArray<PlacesGained> Gains,
    double? AveragePlacesMoved,
    int Retirements)
{
    public static RaceSummary Of(Race race)
    {
        var results = race.Results;

        var winner = results.FirstOrDefault(r => r.Position == 1);

        var gains = results
            .Where(r => r.Outcome == Outcome.Finished && r.Position is not null)
            .Select(r => (Result: r, Grid: EffectiveGrid(r, race)))
            .Where(x => x.Grid is not null)
            .Select(x => new PlacesGained(x.Result, x.Grid!.Value, x.Grid.Value - x.Result.Position!.Value))
            .ToImmutableArray();

        var firstOnGrid = results
            .Where(r => r.Outcome != Outcome.DidNotStart && r.Grid >= 1)
            .MinBy(r => r.Grid);

        var biggestGain = gains
            .OrderByDescending(g => g.Gained)
            .ThenBy(g => g.Result.Position)
            .Cast<PlacesGained?>()
            .FirstOrDefault();

        return new RaceSummary(
            winner,
            winner is null ? null : EffectiveGrid(winner, race),
            firstOnGrid,
            biggestGain,
            gains,
            gains.IsEmpty ? null : gains.Average(g => Math.Abs(g.Gained)),
            results.Count(r => r.Outcome == Outcome.Retired));
    }

    /// <summary>
    /// Grid 0 on a car that started is a pit-lane start, which counts as behind every car that started.
    /// </summary>
    public static int? EffectiveGrid(RaceResult result, Race race)
    {
        if (result.Outcome == Outcome.DidNotStart || result.Grid is null)
        {
            return null;
        }

        return result.Grid == 0
            ? race.Results.Count(r => r.Outcome != Outcome.DidNotStart)
            : result.Grid;
    }
}
