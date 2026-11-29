using System.Collections.Immutable;
using Microsoft.Extensions.Caching.Hybrid;
using RaceAggregator.Application.Ports;
using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Infrastructure.Caching;

public sealed class CachedArticles(IArticleSource inner, HybridCache cache, CacheOptions options) : IArticleSource
{
    private readonly HybridCacheEntryOptions _entry = options.CreateWikipediaEntry();

    // A failing factory throws through GetOrCreateAsync, so nothing is stored for it.
    public async Task<ArticleBatch> GetPagesAsync(int season, IReadOnlyList<string> titles, CancellationToken ct) =>
        await cache.GetOrCreateAsync(
            CacheKeys.Pages(season, titles),
            async token => await inner.GetPagesAsync(season, titles, token),
            _entry,
            cancellationToken: ct);

    public async Task<Article?> GetPageAsync(int season, string title, CancellationToken ct)
    {
        var cached = await cache.GetOrCreateAsync(
            CacheKeys.SeasonArticle(season),
            async token => new Optional<Article>(await inner.GetPageAsync(season, title, token)),
            _entry,
            cancellationToken: ct);
        return cached.Value;
    }

    public async Task<ImmutableArray<string>> SearchSeasonRacesAsync(int season, string term, CancellationToken ct)
    {
        var cached = await cache.GetOrCreateAsync(
            CacheKeys.Search(season, term),
            async token => new CachedItems<string>(await inner.SearchSeasonRacesAsync(season, term, token)),
            _entry,
            cancellationToken: ct);
        return cached.Items;
    }
}
