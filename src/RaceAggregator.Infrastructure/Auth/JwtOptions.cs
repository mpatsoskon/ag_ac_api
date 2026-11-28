using System.ComponentModel.DataAnnotations;

namespace RaceAggregator.Infrastructure.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; set; } = "";

    [Required]
    public string Audience { get; set; } = "";

    [Range(1, 1440)]
    public int LifetimeMinutes { get; set; } = 60;

    // Validated in SigningKey.Create: an empty key is allowed in Development.
    public string SigningKey { get; set; } = "";
}
