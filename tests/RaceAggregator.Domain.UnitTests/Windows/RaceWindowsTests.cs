using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.UnitTests.Windows;

public class RaceWindowsTests
{
    private static readonly WindowSettings Settings = new(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(120));

    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Sao_Paulo_2024_window_uses_the_chequered_flag()
    {
        var w = RaceWindows.For(At("2024-11-03T17:00:00Z"), TimeSpan.FromMilliseconds(7_614_430), At("2024-11-03T17:56:52Z"), Settings);
        w.Start.ShouldBe(At("2024-11-03T15:49:57.570Z"));
        w.End.ShouldBe(At("2024-11-03T17:56:52Z"));
    }

    [Fact]
    public void Spa_2021_window_has_a_sixty_minute_floor()
    {
        var w = RaceWindows.For(At("2021-08-29T13:00:00Z"), TimeSpan.FromMilliseconds(207_071), null, Settings);
        (w.End - w.Start).ShouldBe(TimeSpan.FromMinutes(60));
    }

    [Fact]
    public void Window_without_race_time_uses_the_default()
    {
        var w = RaceWindows.For(At("2021-08-29T13:00:00Z"), null, null, Settings);
        (w.End - w.Start).ShouldBe(TimeSpan.FromMinutes(120));
    }

    [Fact]
    public void Scheduled_start_when_no_chequered_flag()
    {
        var w = RaceWindows.For(At("2023-04-02T05:00:00Z"), TimeSpan.FromMinutes(90), null, Settings);
        w.Start.ShouldBe(At("2023-04-02T05:00:00Z"));
        w.End.ShouldBe(At("2023-04-02T06:30:00Z"));
    }
}
