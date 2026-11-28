namespace RaceAggregator.Infrastructure.Http;

/// <summary>The request limits each provider documents; the default rate limits must stay within them.</summary>
public static class ProviderLimits
{
    public static IReadOnlyDictionary<string, (int? PerSecond, int? PerMinute)> All { get; } =
        new Dictionary<string, (int? PerSecond, int? PerMinute)>
        {
            [ApiNames.Jolpica] = (4, null),
            [ApiNames.OpenF1] = (3, 30),
            [ApiNames.OpenMeteo] = (null, 600),
            [ApiNames.Wikipedia] = (null, 200),
        };
}
