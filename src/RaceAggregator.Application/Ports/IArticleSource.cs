using System.Collections.Immutable;
using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Application.Ports;

public interface IArticleSource
{
    Task<ArticleBatch> GetPagesAsync(int season, IReadOnlyList<string> titles, CancellationToken ct);

    /// <summary>
    /// One page by its title. It is cached once per <paramref name="season"/> whatever the title, so it serves the
    /// season's own article.
    /// </summary>
    /// <returns>Null when the page is missing.</returns>
    Task<Article?> GetPageAsync(int season, string title, CancellationToken ct);

    /// <returns>Titles, most relevant first.</returns>
    Task<ImmutableArray<string>> SearchSeasonRacesAsync(int season, string term, CancellationToken ct);
}
