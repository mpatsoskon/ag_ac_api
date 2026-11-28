using System.Collections.Immutable;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.Records;

public static class RaceAssembler
{
    public static RaceRecord Assemble(
        Race race,
        TrackSession? track,
        ImmutableArray<HourlyReading> hourly,
        Article? article,
        AssemblySettings settings) =>
        new(
            race,
            RaceSummary.Of(race),
            new RaceWindow(race.ScheduledStart, race.ScheduledStart + (race.RaceTime ?? settings.Window.DefaultLength)),
            Track: null,
            Weather: null,
            hourly,
            Conditions: null,
            article);
}
