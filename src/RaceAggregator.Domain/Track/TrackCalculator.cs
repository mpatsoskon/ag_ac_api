using System.Collections.Immutable;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.Track;

public static class TrackCalculator
{
    private const string SafetyCarPrefix = "SAFETY CAR DEPLOYED";
    private const string VirtualSafetyCarPrefix = "VIRTUAL SAFETY CAR DEPLOYED";

    public static RaceControlKind? Classify(RaceControlMessage message)
    {
        if (message.Flag == "RED")
        {
            return RaceControlKind.RedFlag;
        }

        if (message.Message.StartsWith(VirtualSafetyCarPrefix, StringComparison.Ordinal))
        {
            return RaceControlKind.VirtualSafetyCar;
        }

        return message.Message.StartsWith(SafetyCarPrefix, StringComparison.Ordinal) ? RaceControlKind.SafetyCar : null;
    }

    public static TrackMetrics Measure(TrackSession session, RaceWindow window)
    {
        var readings = session.Readings.Where(r => r.Time >= window.Start && r.Time <= window.End).ToList();
        var rainy = readings.Where(r => r.Rainfall).ToList();

        var events = session.Messages
            .Where(m => m.Time >= window.Start && m.Time <= window.End)
            .OrderBy(m => m.Time)
            .Select(m => Classify(m) is { } kind ? new RaceControlEvent(m.Time, m.Lap, kind, m.Message) : null)
            .OfType<RaceControlEvent>()
            .ToImmutableArray();

        return new TrackMetrics(
            readings.Count > 0 ? (double)rainy.Count / readings.Count : null,
            rainy.Count,
            readings.Count,
            rainy.Count > 0 ? rainy.Min(r => r.Time) : null,
            rainy.Count > 0 ? rainy.Max(r => r.Time) : null,
            events.Count(e => e.Kind == RaceControlKind.SafetyCar),
            events.Count(e => e.Kind == RaceControlKind.VirtualSafetyCar),
            events.Count(e => e.Kind == RaceControlKind.RedFlag),
            events);
    }
}
