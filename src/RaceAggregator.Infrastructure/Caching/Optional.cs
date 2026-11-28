using System.ComponentModel;

namespace RaceAggregator.Infrastructure.Caching;

/// <summary>Lets a legitimately missing value be cached as a hit instead of being re-fetched.</summary>
[ImmutableObject(true)]
public sealed record Optional<T>(T? Value);
