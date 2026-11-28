namespace RaceAggregator.Infrastructure.Auth;

public sealed class DemoUserOptions
{
    public const string SectionName = "Auth";

    public List<DemoUserEntry> Users { get; set; } = [];
}

public sealed class DemoUserEntry
{
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "";
}
