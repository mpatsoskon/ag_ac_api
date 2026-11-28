using System.ComponentModel;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Domain.Comparison;

[ImmutableObject(true)]
public sealed record ComparisonInput(
    RaceConditions? Conditions,
    double? AveragePlacesMoved,
    int Retirements,
    bool? WonFromFirstOnGrid,
    int? WinnerGrid,
    int? SafetyCarPeriods)
{
    public static ComparisonInput From(RaceRecord record)
    {
        var summary = record.Summary;
        return new ComparisonInput(
            record.Conditions,
            summary.AveragePlacesMoved,
            summary.Retirements,
            summary.Winner is { } winner && summary.FirstOnGrid is { } first ? winner.Driver.Id == first.Driver.Id : null,
            summary.WinnerEffectiveGrid,
            record.Track is { } track ? track.SafetyCars + track.VirtualSafetyCars : null);
    }
}
