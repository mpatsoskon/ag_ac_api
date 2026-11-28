using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Application.Seasons;

public sealed record EnrichmentContext(int Season, int? OnlyRound, Task<Sourced<Season>> Races, CancellationToken RequestAborted);
