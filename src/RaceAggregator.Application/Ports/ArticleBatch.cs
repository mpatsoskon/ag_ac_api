using System.Collections.Immutable;
using System.ComponentModel;

namespace RaceAggregator.Application.Ports;

[ImmutableObject(true)]
public sealed record ArticleBatch(ImmutableArray<ArticlePage> Pages);
