using System.ComponentModel;

namespace RaceAggregator.Domain.Track;

[ImmutableObject(true)]
public sealed record RaceControlEvent(DateTimeOffset Time, int? Lap, RaceControlKind Kind, string Message);
