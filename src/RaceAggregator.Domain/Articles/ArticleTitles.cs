using System.Text;
using System.Text.RegularExpressions;

namespace RaceAggregator.Domain.Articles;

public static partial class ArticleTitles
{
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

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
