using System.Collections.Immutable;
using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Application.Ports;

public interface IArticleSource
{
    Task<ArticleBatch> GetPagesAsync(int season, IReadOnlyList<string> titles, CancellationToken ct);

    Task<Article?> GetPageAsync(string title, CancellationToken ct);

    /// <returns>Titles, most relevant first.</returns>
    Task<ImmutableArray<string>> SearchSeasonRacesAsync(int season, string term, CancellationToken ct);
}
