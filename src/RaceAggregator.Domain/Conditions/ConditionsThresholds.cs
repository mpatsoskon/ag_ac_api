using System.ComponentModel;

namespace RaceAggregator.Domain.Conditions;

[ImmutableObject(true)]
public sealed record ConditionsThresholds(double TrackWetMinShare = 0.08, double ModelWetMinMm = 0.15);
