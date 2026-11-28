using System.Globalization;
using RaceAggregator.Domain.Conditions;

namespace RaceAggregator.Application.Races;

/// <summary>
/// Validates the string parameters and ranges of <c>GET /api/races</c>. Values are trimmed and matched without
/// regard to case, so naturally typed input such as <c>conditions=Wet</c> or <c>winner= ver </c> is accepted.
/// </summary>
public static class RacesRequestParser
{
    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 50;

    private static readonly (string Name, SortField Field)[] Sorts =
    [
        ("date", SortField.Date),
        ("rainfall", SortField.Rainfall),
        ("rainShare", SortField.RainShare),
        ("placesMoved", SortField.PlacesMoved),
        ("retirements", SortField.Retirements),
        ("winnerGrid", SortField.WinnerGrid),
        ("safetyCarPeriods", SortField.SafetyCarPeriods),
    ];

    /// <summary>The accepted <c>sort</c> names, each also accepted with a leading <c>-</c> for descending.</summary>
    public static IReadOnlyList<string> SortNames { get; } = [.. Sorts.Select(sort => sort.Name)];

    public static (RacesRequest? Request, IReadOnlyDictionary<string, string[]> Errors) Parse(
        GetRacesQuery query, DateOnly todayUtc, int minSeason)
    {
        var errors = new Dictionary<string, string[]>();

        // A season counts as completed from 1 January of the following year.
        var lastSeason = todayUtc.Year - 1;
        if (query.Season is null)
        {
            errors["season"] = ["season is required."];
        }
        else if (query.Season < minSeason || query.Season > lastSeason)
        {
            errors["season"] =
                [string.Create(CultureInfo.InvariantCulture, $"season must be between {minSeason} and {lastSeason}.")];
        }

        var conditions = query.Conditions is null ? null : ParseConditions(query.Conditions);
        if (query.Conditions is not null && conditions is null)
        {
            errors["conditions"] = ["conditions must be wet or dry."];
        }

        var winner = query.Winner?.Trim().ToUpperInvariant();
        if (winner is not null && (winner.Length != 3 || !winner.All(char.IsAsciiLetter)))
        {
            errors["winner"] = ["winner must be a three-letter driver code, e.g. VER."];
        }

        if (query.From > query.To)
        {
            errors["from"] = ["from must not be later than to."];
        }

        if (query.Q is not null)
        {
            errors["q"] = ["q is not supported yet"];
        }

        var sort = query.Sort is null ? new SortSpec(SortField.Date, Descending: false) : ParseSort(query.Sort);
        if (sort is null)
        {
            errors["sort"] =
            [
                $"sort must be one of {string.Join(", ", SortNames)}, with a leading - for descending.",
            ];
        }

        if (query.Page < 1)
        {
            errors["page"] = ["page must be 1 or more."];
        }

        if (query.PageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] =
                [string.Create(CultureInfo.InvariantCulture, $"pageSize must be between 1 and {MaxPageSize}.")];
        }

        if (errors.Count > 0 || query.Season is not { } season || sort is null)
        {
            return (null, errors);
        }

        return (new RacesRequest(
            season,
            conditions,
            winner,
            query.From,
            query.To,
            Term: null,
            sort,
            query.Page ?? 1,
            query.PageSize ?? DefaultPageSize), errors);
    }

    private static WetDry? ParseConditions(string text) => text.Trim().ToLowerInvariant() switch
    {
        "wet" => WetDry.Wet,
        "dry" => WetDry.Dry,
        _ => null,
    };

    private static SortSpec? ParseSort(string text)
    {
        var trimmed = text.Trim();
        var descending = trimmed.StartsWith('-');
        var name = descending ? trimmed[1..] : trimmed;
        foreach (var sort in Sorts)
        {
            if (string.Equals(sort.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return new SortSpec(sort.Field, descending);
            }
        }

        return null;
    }
}
