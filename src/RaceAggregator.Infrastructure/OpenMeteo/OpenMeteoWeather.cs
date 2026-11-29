using System.Collections.Immutable;
using System.Globalization;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Weather;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenMeteo;

public sealed class OpenMeteoWeather(IHttpClientFactory http) : IWeatherSource
{
    private const string Readings = "hourly=temperature_2m,precipitation,wind_speed_10m,wind_gusts_10m,weather_code&timezone=GMT&timeformat=unixtime";

    public async Task<ImmutableArray<HourlyReading>> GetHourlyAsync(GeoPoint location, DateOnly fromUtc, DateOnly toUtc, CancellationToken ct)
    {
        // Invariant culture: a decimal comma would split a coordinate into two values. GMT and Unix seconds
        // keep every timestamp unambiguous; without them the API answers with offset-less local times.
        var url = string.Create(CultureInfo.InvariantCulture,
            $"v1/archive?latitude={location.Latitude}&longitude={location.Longitude}&start_date={fromUtc:yyyy-MM-dd}&end_date={toUtc:yyyy-MM-dd}&{Readings}");
        var response = await http.CreateClient(ApiNames.OpenMeteo).GetJsonAsync<OpenMeteoResponse>(url, ApiNames.OpenMeteo, ct);
        var hourly = response.Hourly ?? throw Malformed("hourly");
        var time = hourly.Time ?? throw Malformed("time");
        var temperature = Column(hourly.Temperature, time, "temperature_2m");
        var precipitation = Column(hourly.Precipitation, time, "precipitation");
        var windSpeed = Column(hourly.WindSpeed, time, "wind_speed_10m");
        var windGusts = Column(hourly.WindGusts, time, "wind_gusts_10m");
        var weatherCode = Column(hourly.WeatherCode, time, "weather_code");
        return [.. time.Select((seconds, i) => new HourlyReading(
            DateTimeOffset.FromUnixTimeSeconds(seconds),
            temperature[i],
            precipitation[i],
            windSpeed[i],
            windGusts[i],
            weatherCode[i]))];
    }

    // The deserializer doesn't enforce constructor parameters, so a column can be missing or shorter than the times.
    private static List<T> Column<T>(List<T>? column, List<long> time, string name) =>
        column is not null && column.Count == time.Count ? column : throw Malformed(name);

    private static SourceUnavailableException Malformed(string field) =>
        new(ApiNames.OpenMeteo, SourceFailure.ProviderError, $"malformed response: {field}");
}
