using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Caching;

public static class CachingRegistration
{
    private const string CachedJolpica = "cached-jolpica";

    public static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CacheOptions>().Bind(configuration.GetSection(CacheOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddHybridCache();

        services.AddKeyedSingleton<IRaceResultsSource>(CachedJolpica, (sp, _) => new CachedRaceResults(
            sp.GetRequiredKeyedService<IRaceResultsSource>(ApiNames.Jolpica),
            ApiNames.Jolpica,
            sp.GetRequiredService<HybridCache>(),
            sp.GetRequiredService<IOptions<CacheOptions>>().Value));

        var firstSeason = configuration.GetValue<int?>("Sources:OpenF1:FirstSeason");
        if (firstSeason is null or < 2018 or > 2100)
        {
            throw new InvalidOperationException(
                "Sources:OpenF1:FirstSeason must be set to a year between 2018 and 2100.");
        }

        services.AddSingleton<NoFallback>();
        services.AddSingleton(sp => new FallbackRaceResults(
            sp.GetRequiredKeyedService<IRaceResultsSource>(CachedJolpica),
            sp.GetRequiredService<NoFallback>(),
            new FallbackSettings(
                ApiNames.Jolpica, "Jolpica", ApiNames.OpenF1, "OpenF1",
                firstSeason.Value)));
        return services;
    }
}
