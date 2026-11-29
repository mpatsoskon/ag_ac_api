using System.Collections.Immutable;
using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Application.Ports;

public interface IArticleSource
{
    Task<ArticleBatch> GetPagesAsync(int season, IReadOnlyList<string> titles, CancellationToken ct);

    /// <summary>The season's own article, titled by <see cref="ArticleTitles.SeasonArticle"/>.</summary>
    /// <returns>Null when the page is missing.</returns>
    Task<Article?> GetSeasonArticleAsync(int season, CancellationToken ct);

    /// <returns>Titles, most relevant first.</returns>
    Task<ImmutableArray<string>> SearchSeasonRacesAsync(int season, string term, CancellationToken ct);
}
