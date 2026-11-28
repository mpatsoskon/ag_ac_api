using System.Collections.Immutable;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Application.Seasons;

public sealed class RaceRecordBuilder(Race race)
{
    public Race Race { get; } = race;

    public TrackSession? Track { get; set; }

    public ImmutableArray<HourlyReading> Hourly { get; set; } = [];

    public Article? Article { get; set; }

    public RaceRecord Build(AssemblySettings settings) => RaceAssembler.Assemble(Race, Track, Hourly, Article, settings);
}
