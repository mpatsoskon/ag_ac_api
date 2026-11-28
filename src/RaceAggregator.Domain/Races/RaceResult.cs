using System.ComponentModel;

namespace RaceAggregator.Domain.Races;

[ImmutableObject(true)]
public sealed record RaceResult(
    Driver Driver,
    string Team,
    int? Position,
    string PositionText,
    int? Grid,
    Outcome Outcome,
    string? Status,
    int Laps);
