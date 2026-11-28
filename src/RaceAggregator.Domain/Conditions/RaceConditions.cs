using System.ComponentModel;

namespace RaceAggregator.Domain.Conditions;

[ImmutableObject(true)]
public sealed record RaceConditions(WetDry Value, ConditionsBasis Basis, WetDry? TrackSensor, WetDry? WeatherModel);
