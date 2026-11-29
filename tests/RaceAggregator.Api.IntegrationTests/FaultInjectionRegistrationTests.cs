using Microsoft.Extensions.DependencyInjection;
using RaceAggregator.Infrastructure.Http;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class FaultInjectionRegistrationTests
{
    [Fact]
    public async Task Handler_is_absent_outside_Development()
    {
        await using var factory = new ApiFactory().WithEnvironment("Production");

        ChainOf(factory, ApiNames.Jolpica).ShouldNotContain(typeof(FaultInjectionHandler));
    }

    [Fact]
    public async Task Handler_sits_right_after_timing_in_Development()
    {
        await using var factory = new ApiFactory();

        foreach (var name in factory.Services.GetServices<ExternalApiName>().Select(api => api.Value))
        {
            var chain = ChainOf(factory, name);
            var timing = chain.IndexOf(typeof(TimingHandler));
            timing.ShouldBeGreaterThanOrEqualTo(0);
            chain[timing + 1].ShouldBe(typeof(FaultInjectionHandler), $"the {name} client's chain");
        }
    }

    private static List<Type> ChainOf(ApiFactory factory, string name)
    {
        var chain = new List<Type>();
        var handler = factory.Services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);
        while (handler is DelegatingHandler delegating)
        {
            chain.Add(delegating.GetType());
            handler = delegating.InnerHandler!;
        }

        return chain;
    }
}
