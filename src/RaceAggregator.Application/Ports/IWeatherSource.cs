using System.Collections.Immutable;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Application.Ports;

public interface IWeatherSource
{
    Task<ImmutableArray<HourlyReading>> GetHourlyAsync(GeoPoint location, DateOnly fromUtc, DateOnly toUtc, CancellationToken ct);
}
