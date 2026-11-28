using System.Collections.Immutable;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Conditions;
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
        AssemblySettings settings)
    {
        var window = RaceWindows.For(race.ScheduledStart, race.RaceTime, track?.ChequeredAt, settings.Window);
        var trackMetrics = track is null ? null : TrackCalculator.Measure(track, window);
        var weather = WeatherCalculator.Summarize(hourly, window);

        return new RaceRecord(
            race,
            RaceSummary.Of(race),
            window,
            trackMetrics,
            weather,
            hourly,
            ConditionsRule.Decide(trackMetrics, weather, settings.Thresholds),
            article);
    }
}
