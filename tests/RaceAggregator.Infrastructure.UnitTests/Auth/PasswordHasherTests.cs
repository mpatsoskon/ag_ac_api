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

    [Theory]
    [InlineData("pbkdf2-sha256$1000$AAAAAAAAAAAAAAAAAAAAAA==$")]
    [InlineData("md5$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$1000$not base64!$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$1000$AAAAAAAAAAAAAAAAAAAAAA==$not base64!")]
    [InlineData("pbkdf2-sha256$0$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$-5$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAA")]
    public void Malformed_hash_never_verifies(string encoded)
    {
        PasswordHasher.Verify("anything", encoded).ShouldBeFalse();
    }
}
