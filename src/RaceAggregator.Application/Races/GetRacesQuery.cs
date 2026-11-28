namespace RaceAggregator.Application.Races;

/// <summary>The query string of <c>GET /api/races</c>, as bound: numbers and dates typed, the rest raw.</summary>
public sealed record GetRacesQuery(int? Season, string? Conditions, string? Winner, DateOnly? From, DateOnly? To,
                                   string? Q, string? Sort, int? Page, int? PageSize);
