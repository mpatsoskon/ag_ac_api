using System.ComponentModel.DataAnnotations;

namespace RaceAggregator.Infrastructure.Auth;

public sealed class TokenEndpointOptions
{
    public const string SectionName = "TokenEndpoint";

    [Range(1, 100_000)]
    public int PermitsPerMinute { get; set; } = 10;
}
