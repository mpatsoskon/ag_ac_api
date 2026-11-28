using System.ComponentModel;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.Records;

[ImmutableObject(true)]
public sealed record AssemblySettings(WindowSettings Window, ConditionsThresholds Thresholds);
