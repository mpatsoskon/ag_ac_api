using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RaceAggregator.Domain.Articles;

public static partial class ArticleTitles
{
    public static string SeasonArticle(int season) =>
        string.Create(CultureInfo.InvariantCulture, $"{season} Formula One World Championship");

    public static string FromUrl(string url)
    {
        var path = url.Split('#', '?')[0].TrimEnd('/');
        var segment = path[(path.LastIndexOf('/') + 1)..];
        return Normalize(Uri.UnescapeDataString(segment));
    }

    // Wikipedia redirects resolve on the normalised form; Jolpica's raw titles differ in encoding and spacing.
    public static string Normalize(string title)
    {
        var text = Whitespace().Replace(title.Replace('_', ' '), " ").Trim().Normalize(NormalizationForm.FormC);
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>The rounds whose titles are among the search hits, in hit order; a hit that matches no round is dropped.</summary>
    public static IReadOnlyList<int> MatchHits(IReadOnlyList<string> hits, IReadOnlyDictionary<string, int> roundsByTitle)
    {
        var rounds = new Dictionary<string, int>();
        foreach (var (title, round) in roundsByTitle)
        {
            rounds.TryAdd(Normalize(title), round);
        }

        return [.. hits
            .Select(hit => rounds.TryGetValue(Normalize(hit), out var round) ? round : (int?)null)
            .OfType<int>()
            .Distinct()];
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
