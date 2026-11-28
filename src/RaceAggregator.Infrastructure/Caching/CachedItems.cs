using System.Collections.Immutable;
using System.ComponentModel;

namespace RaceAggregator.Infrastructure.Caching;

/// <summary>
/// An ImmutableArray is a struct without [ImmutableObject], so HybridCache would deserialize a
/// copy on every hit; wrapping it in a sealed immutable record avoids that.
/// </summary>
[ImmutableObject(true)]
public sealed record CachedItems<T>(ImmutableArray<T> Items);
