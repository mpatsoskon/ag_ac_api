namespace RaceAggregator.Api.Contracts;

/// <summary>The rules every contract applies to timestamps and averages.</summary>
internal static class ContractValues
{
    // Whole seconds in UTC, which System.Text.Json writes as e.g. 2024-11-03T15:49:58Z.
    public static DateTime Time(DateTimeOffset value)
    {
        var ticks = value.UtcTicks + TimeSpan.TicksPerSecond / 2;
        return new DateTime(ticks - ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    public static double? Round2(double? value) =>
        value is null ? null : Math.Round(value.Value, 2, MidpointRounding.AwayFromZero);
}
