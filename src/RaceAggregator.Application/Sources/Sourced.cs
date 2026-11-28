namespace RaceAggregator.Application.Sources;

public sealed record Sourced<T>(T Value, string Provider, DataOrigin Origin, SourceUnavailableException? PrimaryFailure);
