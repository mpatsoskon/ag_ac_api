using System.ComponentModel;

namespace RaceAggregator.Domain.Comparison;

[ImmutableObject(true)]
public sealed record WetVsDry(int RacesWithoutConditions, GroupStats Wet, GroupStats Dry);
