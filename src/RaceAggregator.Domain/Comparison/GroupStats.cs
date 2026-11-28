using System.ComponentModel;

namespace RaceAggregator.Domain.Comparison;

[ImmutableObject(true)]
public sealed record GroupStats(
    int Races,
    double? AveragePlacesMoved,
    double? AverageRetirements,
    double? FirstOnGridWinRate,
    double? AverageWinnerGrid,
    double? AverageSafetyCarPeriods,
    int RacesWithTrackData,
    bool SmallSample);
