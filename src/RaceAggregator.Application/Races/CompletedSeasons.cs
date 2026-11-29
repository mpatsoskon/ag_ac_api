using System.Globalization;

namespace RaceAggregator.Application.Races;

/// <summary>The seasons the API serves: complete ones, from the configured first season to last year.</summary>
internal static class CompletedSeasons
{
    /// <returns>The error message, or null when <paramref name="season"/> is served.</returns>
    public static string? Check(int season, DateOnly todayUtc, int minSeason)
    {
        // A season counts as completed from 1 January of the following year.
        var lastSeason = todayUtc.Year - 1;
        return season < minSeason || season > lastSeason
            ? string.Create(CultureInfo.InvariantCulture, $"season must be between {minSeason} and {lastSeason}.")
            : null;
    }
}
