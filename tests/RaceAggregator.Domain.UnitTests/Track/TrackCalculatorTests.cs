using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.UnitTests.TestData;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.UnitTests.Track;

public class TrackCalculatorTests
{
    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    private static RaceControlMessage Message(string text, string? flag = null) =>
        new(At("2024-05-01T14:00:00Z"), null, null, flag, text);

    [Fact]
    public void Post_race_red_flag_is_not_counted()
    {
        var m = TrackCalculator.Measure(TestRaces.Melbourne2023Session(), new RaceWindow(At("2023-04-02T05:00:00Z"), At("2023-04-02T07:32:38Z")));
        m.RedFlags.ShouldBe(3);
    }

    [Theory]
    [InlineData("SAFETY CAR DEPLOYED", null, RaceControlKind.SafetyCar)]
    [InlineData("VIRTUAL SAFETY CAR DEPLOYED", null, RaceControlKind.VirtualSafetyCar)]
    [InlineData("SAFETY CAR IN THIS LAP", null, null)]
    [InlineData("VIRTUAL SAFETY CAR ENDING", null, null)]
    [InlineData("SAFETY CAR THROUGH THE PIT LANE", null, null)]
    [InlineData("RED FLAG", "RED", RaceControlKind.RedFlag)]
    public void Classify_counts_only_deployments(string text, string? flag, RaceControlKind? expected) =>
        TrackCalculator.Classify(Message(text, flag)).ShouldBe(expected);

    [Fact]
    public void Rain_share_counts_only_readings_inside()
    {
        var window = new RaceWindow(At("2024-05-01T14:00:00Z"), At("2024-05-01T14:03:00Z"));
        var session = new TrackSession(1, window.Start, window.End, null,
        [
            new(At("2024-05-01T13:59:00Z"), true),
            new(At("2024-05-01T14:00:00Z"), true),
            new(At("2024-05-01T14:01:00Z"), false),
            new(At("2024-05-01T14:02:00Z"), true),
            new(At("2024-05-01T14:03:00Z"), false),
            new(At("2024-05-01T14:04:00Z"), true),
        ], []);

        var m = TrackCalculator.Measure(session, window);

        m.Readings.ShouldBe(4);
        m.RainReadings.ShouldBe(2);
        m.RainShare.ShouldBe(0.5);
        m.FirstRainAt.ShouldBe(At("2024-05-01T14:00:00Z"));
        m.LastRainAt.ShouldBe(At("2024-05-01T14:02:00Z"));
    }

    [Fact]
    public void No_readings_gives_null_share()
    {
        var window = new RaceWindow(At("2024-05-01T14:00:00Z"), At("2024-05-01T15:00:00Z"));
        var m = TrackCalculator.Measure(new TrackSession(1, window.Start, window.End, null, [], []), window);
        m.RainShare.ShouldBeNull();
        m.Readings.ShouldBe(0);
    }

    [Fact]
    public void Events_hold_the_classified_messages_in_time_order()
    {
        var window = new RaceWindow(At("2024-05-01T14:00:00Z"), At("2024-05-01T15:00:00Z"));
        var session = new TrackSession(1, window.Start, window.End, null, [],
        [
            new(At("2024-05-01T14:30:00Z"), 12, null, null, "VIRTUAL SAFETY CAR DEPLOYED"),
            new(At("2024-05-01T14:10:00Z"), 3, null, null, "SAFETY CAR DEPLOYED"),
            new(At("2024-05-01T14:20:00Z"), 8, null, null, "SAFETY CAR IN THIS LAP"),
        ]);

        var m = TrackCalculator.Measure(session, window);

        m.Events.Select(e => e.Kind).ShouldBe([RaceControlKind.SafetyCar, RaceControlKind.VirtualSafetyCar]);
        m.SafetyCars.ShouldBe(1);
        m.VirtualSafetyCars.ShouldBe(1);
    }
}
