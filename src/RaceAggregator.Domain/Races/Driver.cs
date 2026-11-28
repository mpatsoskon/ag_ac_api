using System.ComponentModel;

namespace RaceAggregator.Domain.Races;

/// <param name="Id">Jolpica driverId, or the OpenF1 driver number.</param>
[ImmutableObject(true)]
public sealed record Driver(string Id, string? Code, string Name);
