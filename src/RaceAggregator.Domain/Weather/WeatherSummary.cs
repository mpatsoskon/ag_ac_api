using System.ComponentModel;

namespace RaceAggregator.Domain.Weather;

[ImmutableObject(true)]
public sealed record WeatherSummary(double? TemperatureC, double? PrecipitationMm, double? MaxWindKmh, double? MaxGustKmh);
