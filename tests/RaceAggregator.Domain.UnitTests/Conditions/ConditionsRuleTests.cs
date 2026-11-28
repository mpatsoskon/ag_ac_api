using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Domain.UnitTests.Conditions;

public class ConditionsRuleTests
{
    private static TrackMetrics Metrics(double? share) => new(share, 0, 0, null, null, 0, 0, 0, []);

    [Theory]
    [InlineData(0.08, null, WetDry.Wet, ConditionsBasis.TrackSensor)]
    [InlineData(0.0799, 3.0, WetDry.Dry, ConditionsBasis.TrackSensor)]
    [InlineData(null, 0.15, WetDry.Wet, ConditionsBasis.WeatherModel)]
    [InlineData(null, 0.1499, WetDry.Dry, ConditionsBasis.WeatherModel)]
    public void Track_decides_then_model(double? share, double? mm, WetDry value, ConditionsBasis basis)
    {
        var c = ConditionsRule.Decide(share is null ? null : Metrics(share), mm is null ? null : new WeatherSummary(20, mm, 10, 20), new())!;
        c.Value.ShouldBe(value);
        c.Basis.ShouldBe(basis);
    }

    [Fact]
    public void Both_verdicts_are_kept_when_they_disagree()
    {
        var c = ConditionsRule.Decide(Metrics(0.0), new WeatherSummary(20, 0.70, 10, 20), new())!;
        c.TrackSensor.ShouldBe(WetDry.Dry);
        c.WeatherModel.ShouldBe(WetDry.Wet);
        c.Value.ShouldBe(WetDry.Dry);
    }

    [Fact]
    public void Neither_source_gives_null_conditions()
    {
        ConditionsRule.Decide(null, null, new()).ShouldBeNull();
        ConditionsRule.Decide(Metrics(null), null, new()).ShouldBeNull();
    }
}
