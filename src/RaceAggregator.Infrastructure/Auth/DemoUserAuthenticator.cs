using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Auth;

public sealed record DemoUser(string Username, string Role);

public sealed class DemoUserAuthenticator(IOptions<DemoUserOptions> options, Func<string, string, bool>? verify = null)
{
    // Verifying against a real-cost hash for unknown users keeps response time from revealing which usernames exist.
    private static readonly string DummyHash = PasswordHasher.Hash("dummy-password", PasswordHasher.DefaultIterations);

    private readonly Func<string, string, bool> _verify = verify ?? PasswordHasher.Verify;

    public DemoUser? Authenticate(string username, string password)
    {
        var entry = options.Value.Users.FirstOrDefault(u => string.Equals(u.Username, username, StringComparison.Ordinal));
        if (entry is null)
        {
            _verify(password, DummyHash);
            return null;
        }

        return _verify(password, entry.PasswordHash) ? new DemoUser(entry.Username, entry.Role) : null;
    }
}
