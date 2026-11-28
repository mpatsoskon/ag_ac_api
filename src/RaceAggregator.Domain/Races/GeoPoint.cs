using System.ComponentModel;

namespace RaceAggregator.Domain.Races;

[ImmutableObject(true)]
public sealed record GeoPoint(double Latitude, double Longitude);
