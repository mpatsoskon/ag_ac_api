using System.ComponentModel;

namespace RaceAggregator.Domain.Track;

[ImmutableObject(true)]
public sealed record RainReading(DateTimeOffset Time, bool Rainfall);
