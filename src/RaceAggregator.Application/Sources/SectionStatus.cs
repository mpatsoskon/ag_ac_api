namespace RaceAggregator.Application.Sources;

public sealed record SectionStatus(string Section, string Provider, DataOrigin? Origin, SectionState Status, string? Detail);
