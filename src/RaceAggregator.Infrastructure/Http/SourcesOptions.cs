using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Http;

public sealed class SourcesOptions
{
    public const string SectionName = "Sources";

    [Required]
    public string UserAgent { get; set; } = "";

    [ValidateObjectMembers]
    public RetryOptions Retry { get; set; } = new();
}

public sealed class RetryOptions
{
    [Range(0, 60_000)]
    public int BaseDelayMs { get; set; } = 1000;

    [Range(0, 3600)]
    public int MaxRetryAfterSeconds { get; set; } = 5;
}
