using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Ports;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Wikipedia;

public static class WikipediaRegistration
{
    public static IServiceCollection AddWikipedia(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WikipediaOptions>().Bind(configuration.GetSection(WikipediaOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        services.AddExternalApi(
            ApiNames.Wikipedia,
            ConfiguredPolicy.Read<WikipediaOptions>(configuration, WikipediaOptions.SectionName, wikipedia => wikipedia.MaxInFlight),
            (sp, client) => client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<WikipediaOptions>>().Value.BaseUrl));
        services.AddKeyedSingleton<IArticleSource, WikipediaArticles>(ApiNames.Wikipedia);
        services.AddSingleton<IArticleSource>(sp => new CachedArticles(
            sp.GetRequiredKeyedService<IArticleSource>(ApiNames.Wikipedia),
            sp.GetRequiredService<HybridCache>(),
            sp.GetRequiredService<IOptions<CacheOptions>>().Value));
        return services;
    }
}
