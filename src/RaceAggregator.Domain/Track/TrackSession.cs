using System.Collections.Immutable;
using System.ComponentModel;

namespace RaceAggregator.Domain.Track;

[ImmutableObject(true)]
public sealed record TrackSession(
    int SessionKey,
    DateTimeOffset SlotStart,
    DateTimeOffset SlotEnd,
    DateTimeOffset? ChequeredAt,
    ImmutableArray<RainReading> Readings,
    ImmutableArray<RaceControlMessage> Messages);
