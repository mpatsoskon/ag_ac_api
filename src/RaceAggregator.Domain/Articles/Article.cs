using System.ComponentModel;

namespace RaceAggregator.Domain.Articles;

[ImmutableObject(true)]
public sealed record Article(string Title, string? Summary, string Url, string? ThumbnailUrl);
