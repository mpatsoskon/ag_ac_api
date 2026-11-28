using System.ComponentModel.DataAnnotations;
using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Infrastructure.Statistics;

public sealed record StatisticsOptions(BucketThresholds Buckets, int WindowMinutes);

public sealed class RequestStatisticsOptions : IValidatableObject
{
    public const string SectionName = "RequestStatistics";

    [Range(0.001, 3_600_000)]
    public double FastBelowMs { get; set; } = 100;

    [Range(0.001, 3_600_000)]
    public double SlowAboveMs { get; set; } = 200;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SlowAboveMs < FastBelowMs)
        {
            yield return new ValidationResult(
                "SlowAboveMs must be at least FastBelowMs.", [nameof(SlowAboveMs)]);
        }
    }
}
