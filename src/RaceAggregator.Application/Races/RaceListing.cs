using RaceAggregator.Domain.Comparison;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Application.Races;

public static class RaceListing
{
    /// <param name="rankedRounds">
    /// The rounds the search term found, most relevant first; null when the request has no term. Other rounds are left out.
    /// </param>
    public static RacesPage Build(IReadOnlyList<RaceRecord> records, RacesRequest request, IReadOnlyList<int>? rankedRounds, int smallSampleBelow)
    {
        var ranks = rankedRounds?.Select((round, rank) => (round, rank)).ToDictionary(entry => entry.round, entry => entry.rank);
        var filtered = records
            .Where(record => request.Winner is null
                || string.Equals(record.Summary.Winner?.Driver.Code, request.Winner, StringComparison.OrdinalIgnoreCase))
            .Where(record => StartsWithin(record, request.From, request.To))
            .Where(record => ranks is null || ranks.ContainsKey(record.Race.Round))
            .ToList();

        // Computed before the conditions filter, so filtering to wet still compares wet with dry.
        var comparison = WetVsDryCalculator.Compute([.. filtered.Select(ComparisonInput.From)], smallSampleBelow);

        var sorted = Sort(
                filtered.Where(record => request.Conditions is null || record.Conditions?.Value == request.Conditions),
                request.Sort,
                ranks)
            .ToList();

        // Clamped in long arithmetic, so a huge page number gives an empty page instead of overflowing.
        var skip = (int)Math.Min((long)(request.Page - 1) * request.PageSize, sorted.Count);
        return new RacesPage(
            [.. sorted.Skip(skip).Take(request.PageSize)],
            request.Page,
            request.PageSize,
            sorted.Count,
            (sorted.Count + request.PageSize - 1) / request.PageSize,
            comparison);
    }

    private static bool StartsWithin(RaceRecord record, DateOnly? from, DateOnly? to)
    {
        var date = DateOnly.FromDateTime(record.Window.Start.UtcDateTime);
        return (from is null || date >= from) && (to is null || date <= to);
    }

    // A value a race lacks sorts last in both directions; ties go by start, ascending.
    private static IEnumerable<RaceRecord> Sort(IEnumerable<RaceRecord> records, SortSpec sort, Dictionary<int, int>? ranks)
    {
        if (sort.Field == SortField.Date)
        {
            return sort.Descending
                ? records.OrderByDescending(record => record.Window.Start)
                : records.OrderBy(record => record.Window.Start);
        }

        var key = Key(sort.Field, ranks);
        var present = records.OrderBy(record => key(record) is null);
        var ordered = sort.Descending ? present.ThenByDescending(key) : present.ThenBy(key);
        return ordered.ThenBy(record => record.Window.Start);
    }

    private static Func<RaceRecord, double?> Key(SortField field, Dictionary<int, int>? ranks) => field switch
    {
        SortField.Relevance => record => ranks is not null && ranks.TryGetValue(record.Race.Round, out var rank) ? rank : null,
        SortField.Rainfall => record => record.Weather?.PrecipitationMm,
        SortField.RainShare => record => record.Track?.RainShare,
        SortField.PlacesMoved => record => record.Summary.AveragePlacesMoved,
        SortField.Retirements => record => record.Summary.Retirements,
        SortField.WinnerGrid => record => record.Summary.WinnerEffectiveGrid,
        SortField.SafetyCarPeriods => record => record.Track is { } track ? track.SafetyCars + track.VirtualSafetyCars : null,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };
}
