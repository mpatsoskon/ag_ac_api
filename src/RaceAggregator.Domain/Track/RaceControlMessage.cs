using System.ComponentModel;

namespace RaceAggregator.Domain.Track;

[ImmutableObject(true)]
public sealed record RaceControlMessage(DateTimeOffset Time, int? Lap, string? Category, string? Flag, string Message);
