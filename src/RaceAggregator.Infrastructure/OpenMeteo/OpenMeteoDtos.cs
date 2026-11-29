using System.Text.Json.Serialization;

namespace RaceAggregator.Infrastructure.OpenMeteo;

internal sealed record OpenMeteoResponse(OpenMeteoHourly? Hourly);

// The columns are parallel arrays, one entry per hour; a value the model doesn't have is null.
internal sealed record OpenMeteoHourly(
    List<long>? Time,
    [property: JsonPropertyName("temperature_2m")] List<double?>? Temperature,
    List<double?>? Precipitation,
    [property: JsonPropertyName("wind_speed_10m")] List<double?>? WindSpeed,
    [property: JsonPropertyName("wind_gusts_10m")] List<double?>? WindGusts,
    [property: JsonPropertyName("weather_code")] List<int?>? WeatherCode);
