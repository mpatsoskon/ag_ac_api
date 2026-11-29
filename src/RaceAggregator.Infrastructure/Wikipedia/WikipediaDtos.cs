using System.Text.Json.Serialization;

namespace RaceAggregator.Infrastructure.Wikipedia;

internal sealed record WikipediaResponse(WikipediaQuery? Query);

// The page query fills the title maps and pages; the search fills the hits. The deserializer doesn't enforce
// constructor parameters, so every field the mapping needs is checked there.
internal sealed record WikipediaQuery(
    List<WikipediaTitleMap>? Normalized,
    List<WikipediaTitleMap>? Redirects,
    List<WikipediaPage>? Pages,
    List<WikipediaSearchHit>? Search);

internal sealed record WikipediaTitleMap(string? From, string? To);

internal sealed record WikipediaPage(
    string? Title,
    bool Missing,
    string? Extract,
    [property: JsonPropertyName("fullurl")] string? FullUrl,
    WikipediaThumbnail? Thumbnail);

internal sealed record WikipediaThumbnail(string? Source);

internal sealed record WikipediaSearchHit(string? Title);
