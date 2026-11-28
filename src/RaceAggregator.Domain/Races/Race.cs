using System.Collections.Immutable;
using System.ComponentModel;

namespace RaceAggregator.Domain.Races;

[ImmutableObject(true)]
public sealed record Race(
    int Season,
    int Round,
    string Name,
    DateTimeOffset ScheduledStart,
    TimeSpan? RaceTime,
    Circuit Circuit,
    string ArticleTitle,
    ImmutableArray<RaceResult> Results);
