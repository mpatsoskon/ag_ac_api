using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.Weather;

public static class WeatherCalculator
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    public static WeatherSummary? Summarize(IReadOnlyList<HourlyReading> readings, RaceWindow window)
    {
        // A record stamped T reports the hour (T - 1 h, T].
        var overlapping = readings
            .Select(r => (Reading: r, Share: OverlapShare(r.Time, window)))
            .Where(x => x.Share > 0)
            .ToList();
        if (overlapping.Count == 0)
        {
            return null;
        }

        var rain = overlapping.Where(x => x.Reading.PrecipitationMm is not null).ToList();
        var gusts = overlapping.Select(x => x.Reading.GustKmh).OfType<double>().ToList();
        var instants = readings.Where(r => r.Time >= FloorToHour(window.Start) && r.Time <= CeilingToHour(window.End)).ToList();
        var temperatures = instants.Select(r => r.TemperatureC).OfType<double>().ToList();
        var winds = instants.Select(r => r.WindKmh).OfType<double>().ToList();

        return new WeatherSummary(
            temperatures.Count > 0 ? temperatures.Average() : null,
            rain.Count > 0 ? rain.Sum(x => x.Reading.PrecipitationMm!.Value * x.Share) : null,
            winds.Count > 0 ? winds.Max() : null,
            gusts.Count > 0 ? gusts.Max() : null);
    }

    public static IReadOnlyList<HourlyReading> Hourly(IReadOnlyList<HourlyReading> readings, RaceWindow window) =>
        [.. readings.Where(r => r.Time >= window.Start - Hour && r.Time <= window.End + Hour)];

    private static double OverlapShare(DateTimeOffset recordTime, RaceWindow window)
    {
        var from = recordTime - Hour > window.Start ? recordTime - Hour : window.Start;
        var to = recordTime < window.End ? recordTime : window.End;
        return to > from ? (to - from) / Hour : 0;
    }

    private static DateTimeOffset FloorToHour(DateTimeOffset time) =>
        new(time.UtcTicks - time.UtcTicks % Hour.Ticks, TimeSpan.Zero);

    private static DateTimeOffset CeilingToHour(DateTimeOffset time) =>
        time.UtcTicks % Hour.Ticks == 0 ? time : FloorToHour(time) + Hour;
}
