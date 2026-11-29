using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.Caching;
using StackExchange.Redis;

namespace RaceAggregator.Infrastructure.UnitTests.Caching;

public sealed class RedisRegistrationTests
{
    private static ServiceCollection Register(string? connectionString)
    {
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:Redis"] = connectionString };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddCaching(configuration);
        return services;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Redis_is_registered_only_with_a_connection_string(string? blank)
    {
        Register(blank).ShouldNotContain(descriptor => descriptor.ServiceType == typeof(IDistributedCache));
        Register("localhost:6379").ShouldContain(descriptor => descriptor.ServiceType == typeof(IDistributedCache));
    }

    [Fact]
    public void Redis_fails_fast_when_disconnected()
    {
        using var provider = Register("localhost:6379").BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<RedisCacheOptions>>().Value.ConfigurationOptions!;

        options.EndPoints.Single().ToString().ShouldEndWith("localhost:6379");
        options.AbortOnConnectFail.ShouldBeFalse();
        options.BacklogPolicy.ShouldBe(BacklogPolicy.FailFast);
        options.ConnectTimeout.ShouldBe(1000);
        options.AsyncTimeout.ShouldBe(1000);
        options.SyncTimeout.ShouldBe(1000);
    }
}
