using System.ComponentModel;

namespace RaceAggregator.Domain.Windows;

[ImmutableObject(true)]
public sealed record RaceWindow(DateTimeOffset Start, DateTimeOffset End);
