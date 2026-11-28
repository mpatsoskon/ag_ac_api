using System.ComponentModel;

namespace RaceAggregator.Domain.Windows;

[ImmutableObject(true)]
public sealed record WindowSettings(TimeSpan MinLength, TimeSpan DefaultLength);
