using System.Collections.Immutable;
using System.ComponentModel;
using RaceAggregator.Domain.Races;

namespace RaceAggregator.Application.Ports;

[ImmutableObject(true)]
public sealed record Season(int Year, ImmutableArray<Race> Races);
