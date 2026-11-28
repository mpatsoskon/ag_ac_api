using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using RaceAggregator.Domain.Races;

namespace RaceAggregator.Infrastructure.Caching;

public static class CacheKeys
{
    public static string Season(string provider, int season) =>
        $"v1:{Lower(provider)}:season:{Num(season)}";

    public static string Sessions(int season) => $"v1:openf1:sessions:{Num(season)}";

    public static string Track(int season) => $"v1:openf1:track:{Num(season)}";

    public static string Weather(GeoPoint point, DateOnly from, DateOnly to) =>
        string.Create(CultureInfo.InvariantCulture,
            $"v1:om:wx:{point.Latitude:F2}:{point.Longitude:F2}:{from:yyyy-MM-dd}:{to:yyyy-MM-dd}");

    // Titles are case-sensitive on Wikipedia, so they are hashed as given.
    public static string Pages(int season, IReadOnlyList<string> titles)
    {
        var sorted = titles.Order(StringComparer.Ordinal);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', sorted)));
        return $"v1:wiki:pages:{Num(season)}:{Convert.ToHexStringLower(hash)[..16]}";
    }

    public static string SeasonArticle(int season) => $"v1:wiki:season:{Num(season)}";

    public static string Search(int season, string term)
    {
        var collapsed = string.Join(' ', term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return Lower($"v1:wiki:search:{Num(season)}:{collapsed}");
    }

    private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Lower(string key) => key.Trim().ToLowerInvariant();
}
