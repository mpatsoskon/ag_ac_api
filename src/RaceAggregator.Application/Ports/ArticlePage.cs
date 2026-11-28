using System.ComponentModel;
using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Application.Ports;

/// <param name="Article">Null when the page is missing.</param>
[ImmutableObject(true)]
public sealed record ArticlePage(string RequestedTitle, string ResolvedTitle, Article? Article);
