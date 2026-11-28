using System.ComponentModel.DataAnnotations;

namespace RaceAggregator.Api.Composition;

public sealed class ConditionsOptions
{
    public const string SectionName = "Conditions";

    [Range(0.0, 1.0, MinimumIsExclusive = true)]
    public double TrackWetMinShare { get; set; } = 0.08;

    [Range(0.0, 1000.0)]
    public double ModelWetMinMm { get; set; } = 0.15;

    [Range(1, 1440)]
    public int MinWindowMinutes { get; set; } = 60;

    [Range(1, 1440)]
    public int DefaultRaceMinutes { get; set; } = 120;

    [Range(1, 100)]
    public int SmallSampleBelow { get; set; } = 5;
}
