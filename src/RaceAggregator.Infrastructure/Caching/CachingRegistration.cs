using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.OpenF1;
using StackExchange.Redis;

namespace RaceAggregator.Infrastructure.Caching;

public static class CachingRegistration
{
    private const string CachedJolpica = "cached-jolpica";
    private const string CachedOpenF1 = "cached-openf1";

    public static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CacheOptions>().Bind(configuration.GetSection(CacheOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddHybridCache();
        AddRedisWhenConfigured(services, configuration.GetConnectionString("Redis"));

        services.AddKeyedSingleton<IRaceResultsSource>(CachedJolpica, (sp, _) => new CachedRaceResults(
            sp.GetRequiredKeyedService<IRaceResultsSource>(ApiNames.Jolpica),
            ApiNames.Jolpica,
            sp.GetRequiredService<HybridCache>(),
            sp.GetRequiredService<IOptions<CacheOptions>>().Value));
        services.AddKeyedSingleton<IRaceResultsSource>(CachedOpenF1, (sp, _) => new CachedRaceResults(
            sp.GetRequiredKeyedService<IRaceResultsSource>(ApiNames.OpenF1),
            ApiNames.OpenF1,
            sp.GetRequiredService<HybridCache>(),
            sp.GetRequiredService<IOptions<CacheOptions>>().Value));

        services.AddSingleton(sp => new FallbackRaceResults(
            sp.GetRequiredKeyedService<IRaceResultsSource>(CachedJolpica),
            sp.GetRequiredKeyedService<IRaceResultsSource>(CachedOpenF1),
            new FallbackSettings(
                ApiNames.Jolpica, "Jolpica", ApiNames.OpenF1, "OpenF1",
                sp.GetRequiredService<IOptions<OpenF1Options>>().Value.FirstSeason)));
        return services;
    }

    private static void AddRedisWhenConfigured(IServiceCollection services, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var redis = ConfigurationOptions.Parse(connectionString);
        // Queued commands would make every cache miss wait about 6 s while Redis is down.
        redis.AbortOnConnectFail = false;
        redis.BacklogPolicy = BacklogPolicy.FailFast;
        redis.ConnectTimeout = 1000;
        redis.AsyncTimeout = 1000;
        redis.SyncTimeout = 1000;
        services.AddStackExchangeRedisCache(options => options.ConfigurationOptions = redis);
    }
}
