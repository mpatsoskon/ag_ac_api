using System.Collections.Immutable;
using System.Globalization;
using RaceAggregator.Application.Ports;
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
        var hourly = (await http.CreateClient(ApiNames.OpenMeteo).GetJsonAsync<OpenMeteoResponse>(url, ApiNames.OpenMeteo, ct)).Hourly;
        return [.. hourly.Time.Select((seconds, i) => new HourlyReading(
            DateTimeOffset.FromUnixTimeSeconds(seconds),
            hourly.Temperature[i],
            hourly.Precipitation[i],
            hourly.WindSpeed[i],
            hourly.WindGusts[i],
            hourly.WeatherCode[i]))];
    }
}
