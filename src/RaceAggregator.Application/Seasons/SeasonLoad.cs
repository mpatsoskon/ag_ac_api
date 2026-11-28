using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Application.Seasons;

public sealed record SeasonLoad(int Season, IReadOnlyList<RaceRecord> Races, IReadOnlyList<SectionStatus> Sources);
