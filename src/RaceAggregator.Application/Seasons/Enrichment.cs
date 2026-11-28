using RaceAggregator.Application.Sources;

namespace RaceAggregator.Application.Seasons;

/// <param name="Contributions">Keyed by round.</param>
public sealed record Enrichment(SectionStatus Status, IReadOnlyDictionary<int, Action<RaceRecordBuilder>> Contributions);
