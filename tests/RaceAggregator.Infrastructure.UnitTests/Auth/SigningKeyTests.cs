using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Logging;
using RaceAggregator.Infrastructure.Auth;
using Shouldly;

namespace RaceAggregator.Infrastructure.UnitTests.Auth;

public class SigningKeyTests
{
    [Fact]
    public void Short_signing_key_outside_development_fails()
    {
        var options = new JwtOptions { SigningKey = "too-short" };

        Should.Throw<InvalidOperationException>(
            () => SigningKey.Create(options, new FakeEnvironment("Production"), new FakeLogger()));
    }

    [Fact]
    public void Missing_signing_key_outside_development_fails()
    {
        Should.Throw<InvalidOperationException>(
            () => SigningKey.Create(new JwtOptions(), new FakeEnvironment("Production"), new FakeLogger()));
    }

    [Fact]
    public void Missing_signing_key_in_development_gets_a_random_key_and_a_warning()
    {
        var logger = new FakeLogger();

        var key = SigningKey.Create(new JwtOptions(), new FakeEnvironment("Development"), logger);

        key.Key.KeySize.ShouldBe(512);
        logger.Collector.GetSnapshot().ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }
}
