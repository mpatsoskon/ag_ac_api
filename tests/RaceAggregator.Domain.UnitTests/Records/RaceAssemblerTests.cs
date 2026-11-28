using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.UnitTests.TestData;
using RaceAggregator.Domain.Weather;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.UnitTests.Records;

public class RaceAssemblerTests
{
    private static readonly AssemblySettings Settings = new(new WindowSettings(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(120)), new ConditionsThresholds());

    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Assembler_without_chequered_flag_or_readings_lets_the_model_decide()
    {
        var race = TestRaces.SaoPaulo2024();   // scheduled 2024-11-03 17:00Z, race time 2:06:54
        var session = new TrackSession(1, race.ScheduledStart, race.ScheduledStart.AddHours(2), null, [], []);
        HourlyReading[] hourly = [new(At("2024-11-03T19:00:00Z"), 20, 0.4, 10, 20, null)];

        var record = RaceAssembler.Assemble(race, session, [.. hourly], null, Settings);

        record.Window.Start.ShouldBe(race.ScheduledStart);
        record.Window.End.ShouldBe(race.ScheduledStart + race.RaceTime!.Value);
        record.Track!.RainShare.ShouldBeNull();
        record.Weather!.PrecipitationMm.ShouldNotBeNull();
        record.Conditions!.Basis.ShouldBe(ConditionsBasis.WeatherModel);
        record.Conditions.Value.ShouldBe(WetDry.Wet);
        record.Hourly.ShouldBe(hourly);
    }

    [Fact]
    public void Chequered_flag_moves_the_window_and_the_sensor_decides()
    {
        var race = TestRaces.SaoPaulo2024();
        var chequered = At("2024-11-03T17:56:52Z");
        var start = chequered - race.RaceTime!.Value;
        var session = new TrackSession(1, race.ScheduledStart, race.ScheduledStart.AddHours(2), chequered,
            [new RainReading(start.AddMinutes(1), true), new RainReading(start.AddMinutes(2), false)], []);

        var record = RaceAssembler.Assemble(race, session, [], null, Settings);

        record.Window.Start.ShouldBe(start);
        record.Window.End.ShouldBe(chequered);
        record.Conditions!.Basis.ShouldBe(ConditionsBasis.TrackSensor);
        record.Conditions.Value.ShouldBe(WetDry.Wet);
        record.Weather.ShouldBeNull();
    }

    [Fact]
    public void Without_track_or_weather_there_is_no_conditions()
    {
        var record = RaceAssembler.Assemble(TestRaces.SaoPaulo2024(), null, [], null, Settings);

        record.Track.ShouldBeNull();
        record.Weather.ShouldBeNull();
        record.Conditions.ShouldBeNull();
    }
}
