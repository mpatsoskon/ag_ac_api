namespace RaceAggregator.Domain.Windows;

public static class RaceWindows
{
    public static RaceWindow For(DateTimeOffset scheduledStart, TimeSpan? raceTime, DateTimeOffset? chequeredAt, WindowSettings settings)
    {
        var start = raceTime is { } time && chequeredAt is { } flag ? flag - time : scheduledStart;
        var length = raceTime is { } raced
            ? (raced > settings.MinLength ? raced : settings.MinLength)
            : settings.DefaultLength;
        return new RaceWindow(start, start + length);
    }
}
