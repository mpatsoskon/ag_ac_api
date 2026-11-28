using RaceAggregator.Domain.Conditions;

namespace RaceAggregator.Domain.Comparison;

public static class WetVsDryCalculator
{
    public static WetVsDry Compute(IReadOnlyList<ComparisonInput> races, int smallSampleBelow) => new(
        races.Count(race => race.Conditions is null),
        Stats(races, WetDry.Wet, smallSampleBelow),
        Stats(races, WetDry.Dry, smallSampleBelow));

    private static GroupStats Stats(IReadOnlyList<ComparisonInput> races, WetDry group, int smallSampleBelow)
    {
        var members = races.Where(race => race.Conditions?.Value == group).ToList();
        var safetyCarPeriods = members.Where(race => race.SafetyCarPeriods is not null).Select(race => (double)race.SafetyCarPeriods!.Value).ToList();
        var firstOnGridResults = members.Where(race => race.WonFromFirstOnGrid is not null).Select(race => race.WonFromFirstOnGrid!.Value ? 1.0 : 0.0);

        return new GroupStats(
            members.Count,
            Average(members.Where(race => race.AveragePlacesMoved is not null).Select(race => race.AveragePlacesMoved!.Value)),
            Average(members.Select(race => (double)race.Retirements)),
            Average(firstOnGridResults),
            Average(members.Where(race => race.WinnerGrid is not null).Select(race => (double)race.WinnerGrid!.Value)),
            Average(safetyCarPeriods),
            safetyCarPeriods.Count,
            members.Count < smallSampleBelow);
    }

    private static double? Average(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : list.Average();
    }
}
