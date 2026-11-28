using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.Auth;
using Shouldly;

namespace RaceAggregator.Infrastructure.UnitTests.Auth;

public class DemoUserAuthenticatorTests
{
    private static IOptions<DemoUserOptions> Users() => Options.Create(new DemoUserOptions
    {
        Users = [new DemoUserEntry { Username = "demo", PasswordHash = PasswordHasher.Hash("demo-pass", 1_000), Role = "user" }]
    });

    [Fact]
    public void Known_user_with_the_right_password_is_authenticated()
    {
        var user = new DemoUserAuthenticator(Users()).Authenticate("demo", "demo-pass");

        user.ShouldBe(new DemoUser("demo", "user"));
    }

    [Fact]
    public void Wrong_password_is_rejected()
    {
        new DemoUserAuthenticator(Users()).Authenticate("demo", "nope").ShouldBeNull();
    }

    [Fact]
    public void Unknown_user_is_still_verified_against_a_hash()
    {
        var calls = 0;
        var authenticator = new DemoUserAuthenticator(Users(), (_, _) =>
        {
            calls++;
            return false;
        });

        authenticator.Authenticate("ghost", "whatever").ShouldBeNull();

        calls.ShouldBe(1);
    }
}
