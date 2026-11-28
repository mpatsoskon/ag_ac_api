using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Ports;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenMeteo;

public static class OpenMeteoRegistration
{
    public static IServiceCollection AddOpenMeteo(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OpenMeteoOptions>().Bind(configuration.GetSection(OpenMeteoOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        services.AddExternalApi(
            ApiNames.OpenMeteo,
            ConfiguredPolicy.Read<OpenMeteoOptions>(configuration, OpenMeteoOptions.SectionName),
            (sp, client) => client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<OpenMeteoOptions>>().Value.BaseUrl));
        services.AddKeyedSingleton<IWeatherSource, OpenMeteoWeather>(ApiNames.OpenMeteo);
        services.AddSingleton<IWeatherSource>(sp => new CachedWeather(
            sp.GetRequiredKeyedService<IWeatherSource>(ApiNames.OpenMeteo),
            sp.GetRequiredService<HybridCache>(),
            sp.GetRequiredService<IOptions<CacheOptions>>().Value));
        return services;
    }
}
