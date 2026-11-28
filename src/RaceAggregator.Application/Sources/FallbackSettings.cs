namespace RaceAggregator.Application.Sources;

public sealed record FallbackSettings(
    string PrimaryProvider,
    string PrimaryDisplayName,
    string FallbackProvider,
    string FallbackDisplayName,
    int FallbackFirstSeason);
