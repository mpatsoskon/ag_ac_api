using System.Collections.Immutable;
using System.ComponentModel;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.Records;

[ImmutableObject(true)]
public sealed record RaceRecord(
    Race Race,
    RaceSummary Summary,
    RaceWindow Window,
    TrackMetrics? Track,
    WeatherSummary? Weather,
    ImmutableArray<HourlyReading> Hourly,
    RaceConditions? Conditions,
    Article? Article);
