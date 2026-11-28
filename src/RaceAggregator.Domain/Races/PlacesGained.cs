using System.ComponentModel;

namespace RaceAggregator.Domain.Races;

[ImmutableObject(true)]
public sealed record PlacesGained(RaceResult Result, int EffectiveGrid, int Gained);
