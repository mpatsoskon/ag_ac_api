using RaceAggregator.Domain.Conditions;

namespace RaceAggregator.Application.Races;

/// <summary>A validated <see cref="GetRacesQuery"/>, with defaults applied.</summary>
public sealed record RacesRequest(int Season, WetDry? Conditions, string? Winner, DateOnly? From, DateOnly? To,
                                  string? Term, SortSpec Sort, int Page, int PageSize);
