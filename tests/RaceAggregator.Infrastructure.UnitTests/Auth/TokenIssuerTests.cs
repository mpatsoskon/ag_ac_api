using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using RaceAggregator.Infrastructure.Auth;
using Shouldly;

namespace RaceAggregator.Infrastructure.UnitTests.Auth;

public class TokenIssuerTests
{
    [Fact]
    public void Token_carries_the_configured_claims_and_lifetime()
    {
        var options = new JwtOptions
        {
            Issuer = "race-aggregator",
            Audience = "race-aggregator",
            LifetimeMinutes = 60,
            SigningKey = new string('k', 48)
        };
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-11-28T09:00:00Z"));
        var key = SigningKey.Create(options, new FakeEnvironment("Production"), new FakeLogger());
        var issuer = new TokenIssuer(Options.Create(options), key, time);

        var issued = issuer.Issue(new DemoUser("admin", "admin"));

        issued.ExpiresAt.ShouldBe(DateTimeOffset.Parse("2026-11-28T10:00:00Z"));
        var token = new JsonWebToken(issued.AccessToken);
        token.Alg.ShouldBe("HS256");
        token.Issuer.ShouldBe("race-aggregator");
        token.Audiences.ShouldContain("race-aggregator");
        token.ValidFrom.ShouldBe(DateTime.Parse("2026-11-28T09:00:00Z").ToUniversalTime());
        token.GetClaim("sub").Value.ShouldBe("admin");
        token.GetClaim("role").Value.ShouldBe("admin");
        token.GetClaim("name").Value.ShouldBe("admin");
        token.Id.ShouldNotBeNullOrEmpty();
    }
}
