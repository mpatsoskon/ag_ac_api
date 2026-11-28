using System.Collections.Immutable;
using System.ComponentModel;
using RaceAggregator.Domain.Track;

namespace RaceAggregator.Application.Ports;

[ImmutableObject(true)]
public sealed record SeasonTrackData(int Year, ImmutableArray<TrackSession> RaceSessions);
