using RaceAggregator.Infrastructure.Auth;
using Shouldly;

namespace RaceAggregator.Infrastructure.UnitTests.Auth;

public class PasswordHasherTests
{
    [Fact]
    public void Hash_verifies_the_right_password_only()
    {
        var encoded = PasswordHasher.Hash("secret", 1_000);

        encoded.ShouldStartWith("pbkdf2-sha256$1000$");
        PasswordHasher.Verify("secret", encoded).ShouldBeTrue();
        PasswordHasher.Verify("Secret", encoded).ShouldBeFalse();
    }
}
