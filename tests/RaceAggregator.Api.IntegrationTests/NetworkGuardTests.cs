using Microsoft.Extensions.DependencyInjection;
using RaceAggregator.Infrastructure.Http;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class NetworkGuardTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void Every_named_client_uses_the_fake()
    {
        var names = factory.Services.GetServices<ExternalApiName>().Select(api => api.Value).ToList();
        var handlers = factory.Services.GetRequiredService<IHttpMessageHandlerFactory>();

        names.ShouldNotBeEmpty();
        foreach (var name in names)
        {
            var handler = handlers.CreateHandler(name);
            while (handler is DelegatingHandler delegating)
            {
                handler = delegating.InnerHandler!;
            }

            handler.ShouldBeSameAs(factory.Network, $"the primary handler of the {name} client");
        }
    }
}
