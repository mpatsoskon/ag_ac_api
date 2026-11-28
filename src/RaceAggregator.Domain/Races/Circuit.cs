using System.ComponentModel;

namespace RaceAggregator.Domain.Races;

[ImmutableObject(true)]
public sealed record Circuit(string Name, string Locality, string Country, GeoPoint? Location);
