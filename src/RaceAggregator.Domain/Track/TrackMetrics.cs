using System.Collections.Immutable;
using System.ComponentModel;

namespace RaceAggregator.Domain.Track;

[ImmutableObject(true)]
public sealed record TrackMetrics(
    double? RainShare,
    int RainReadings,
    int Readings,
    DateTimeOffset? FirstRainAt,
    DateTimeOffset? LastRainAt,
    int SafetyCars,
    int VirtualSafetyCars,
    int RedFlags,
    ImmutableArray<RaceControlEvent> Events);
