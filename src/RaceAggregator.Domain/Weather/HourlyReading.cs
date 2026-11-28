using System.ComponentModel;

namespace RaceAggregator.Domain.Weather;

[ImmutableObject(true)]
public sealed record HourlyReading(
    DateTimeOffset Time,
    double? TemperatureC,
    double? PrecipitationMm,
    double? WindKmh,
    double? GustKmh,
    int? WeatherCode);
