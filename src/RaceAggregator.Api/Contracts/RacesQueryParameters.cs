using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using RaceAggregator.Application.Races;

namespace RaceAggregator.Api.Contracts;

// [Description] must target the property: on the constructor parameter it breaks the OpenAPI document.
public sealed record RacesQueryParameters(
    [property: FromQuery(Name = "season"), Description("A completed season, from Seasons:Min (2007) to last year. Required.")]
    int? Season,
    [property: FromQuery(Name = "conditions"), Description("wet or dry. Races without a verdict match neither.")]
    string? Conditions,
    [property: FromQuery(Name = "winner"), Description("The winner's three-letter driver code, e.g. VER. Case-insensitive.")]
    string? Winner,
    [property: FromQuery(Name = "from"), Description("Earliest race start date in UTC, yyyy-MM-dd, inclusive.")]
    DateOnly? From,
    [property: FromQuery(Name = "to"), Description("Latest race start date in UTC, yyyy-MM-dd, inclusive.")]
    DateOnly? To,
    [property: FromQuery(Name = "q"), Description("Keeps the races whose Wikipedia article matches this search term: letters, digits, spaces, apostrophes and hyphens between letters, at most 100 characters.")]
    string? Q,
    [property: FromQuery(Name = "sort"), Description("The sort key, with a leading - for descending. Default date; relevance needs q.")]
    string? Sort,
    [property: FromQuery(Name = "page"), Description("The page number, from 1. Default 1.")]
    int? Page,
    [property: FromQuery(Name = "pageSize"), Description("Races per page, 1 to 50. Default 25.")]
    int? PageSize)
{
    public GetRacesQuery ToQuery() => new(Season, Conditions, Winner, From, To, Q, Sort, Page, PageSize);
}
