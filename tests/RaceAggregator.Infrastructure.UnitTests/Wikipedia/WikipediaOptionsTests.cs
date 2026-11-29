using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;
using RaceAggregator.Infrastructure.Wikipedia;

namespace RaceAggregator.Infrastructure.UnitTests.Wikipedia;

public class WikipediaOptionsTests
{
    private static ServiceProvider Build(params (string Key, string? Value)[] settings) =>
        new ServiceCollection()
            .AddInfrastructure(DefaultSettings.Load(settings), new FakeEnvironment("Production"))
            .BuildServiceProvider();

    [Fact]
    public void At_most_three_calls_are_in_flight()
    {
        // A bucket this large refuses nothing, so only the in-flight cap can refuse the fourth.
        using var services = Build(("Sources:Wikipedia:RateLimit:TokenLimit", "1000"));
        var limiter = services.GetRequiredKeyedService<RateLimiter>(ApiNames.Wikipedia);

        var leases = Enumerable.Range(0, 3).Select(_ => limiter.AttemptAcquire()).ToList();
        using var fourth = limiter.AttemptAcquire();

        leases.ShouldAllBe(lease => lease.IsAcquired);
        fourth.IsAcquired.ShouldBeFalse();
        foreach (var lease in leases)
        {
            lease.Dispose();
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void In_flight_cap_must_be_at_least_one(string maxInFlight)
    {
        using var services = Build(("Sources:Wikipedia:MaxInFlight", maxInFlight));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<WikipediaOptions>>().Value);
    }
}
