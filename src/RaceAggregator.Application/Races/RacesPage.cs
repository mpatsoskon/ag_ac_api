using RaceAggregator.Domain.Comparison;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Application.Races;

public sealed record RacesPage(IReadOnlyList<RaceRecord> Items, int Page, int PageSize, int TotalItems, int TotalPages, WetVsDry Comparison);
