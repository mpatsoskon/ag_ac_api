using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Auth;

public sealed class DemoUserOptions
{
    public const string SectionName = "Auth";

    [ValidateEnumeratedItems]
    public List<DemoUserEntry> Users { get; set; } = [];
}

public sealed class DemoUserEntry
{
    [Required]
    public string Username { get; set; } = "";

    [Required]
    public string PasswordHash { get; set; } = "";

    [Required]
    public string Role { get; set; } = "";
}
