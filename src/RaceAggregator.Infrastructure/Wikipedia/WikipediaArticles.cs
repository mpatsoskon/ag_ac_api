using System.Collections.Immutable;
using System.Globalization;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Wikipedia;

public sealed class WikipediaArticles(IHttpClientFactory http) : IArticleSource
{
    // The API returns at most 20 intro extracts per call.
    private const int TitlesPerCall = 20;

    private const string PageQuery =
        "w/api.php?action=query&format=json&formatversion=2&redirects=1&prop=extracts%7Cpageimages%7Cinfo"
        + "&exintro=1&explaintext=1&piprop=thumbnail&pithumbsize=330&inprop=url&titles=";

    public async Task<ArticleBatch> GetPagesAsync(int season, IReadOnlyList<string> titles, CancellationToken ct)
    {
        var client = http.CreateClient(ApiNames.Wikipedia);
        var calls = titles.Chunk(TitlesPerCall).Select(chunk => QueryAsync(client, chunk, ct)).ToList();
        var chunks = await Task.WhenAll(calls);
        return new ArticleBatch([.. chunks.SelectMany(pages => pages)]);
    }

    public async Task<Article?> GetSeasonArticleAsync(int season, CancellationToken ct)
    {
        var pages = await QueryAsync(http.CreateClient(ApiNames.Wikipedia), [ArticleTitles.SeasonArticle(season)], ct);
        return pages.FirstOrDefault()?.Article;
    }

    public async Task<ImmutableArray<string>> SearchSeasonRacesAsync(int season, string term, CancellationToken ct)
    {
        var search = string.Create(CultureInfo.InvariantCulture, $"{term} incategory:\"{season} Formula One races\"");
        var response = await http.CreateClient(ApiNames.Wikipedia).GetJsonAsync<WikipediaResponse>(
            $"w/api.php?action=query&format=json&list=search&srsearch={Uri.EscapeDataString(search)}&srlimit=50&srprop=",
            ApiNames.Wikipedia,
            ct);
        var hits = response.Query?.Search ?? throw Malformed("search");
        return [.. hits.Select(hit => hit.Title ?? throw Malformed("title"))];
    }

    // Each requested title is followed through Wikipedia's normalisation and redirect maps to the page it names.
    private static async Task<List<ArticlePage>> QueryAsync(HttpClient client, string[] titles, CancellationToken ct)
    {
        var response = await client.GetJsonAsync<WikipediaResponse>(
            PageQuery + Uri.EscapeDataString(string.Join('|', titles)), ApiNames.Wikipedia, ct);
        var query = response.Query ?? throw Malformed("query");
        var pages = (query.Pages ?? throw Malformed("pages")).ToDictionary(page => page.Title ?? throw Malformed("title"));
        var normalized = TitleMap(query.Normalized);
        var redirects = TitleMap(query.Redirects);
        var found = new List<ArticlePage>();
        foreach (var title in titles)
        {
            var name = normalized.GetValueOrDefault(title, title);
            var resolved = redirects.GetValueOrDefault(name, name);
            if (pages.TryGetValue(resolved, out var page))
            {
                found.Add(new ArticlePage(title, resolved, page.Missing ? null : new Article(
                    resolved, page.Extract, page.FullUrl ?? throw Malformed("fullurl"), page.Thumbnail?.Source)));
            }
        }

        return found;
    }

    private static Dictionary<string, string> TitleMap(List<WikipediaTitleMap>? entries) =>
        entries?.ToDictionary(entry => entry.From ?? throw Malformed("from"), entry => entry.To ?? throw Malformed("to")) ?? [];

    private static SourceUnavailableException Malformed(string field) =>
        new(ApiNames.Wikipedia, SourceFailure.ProviderError, $"malformed response: {field}");
}
