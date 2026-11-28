using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Ports;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenF1;

public static class OpenF1Registration
{
    public static IServiceCollection AddOpenF1(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OpenF1Options>().Bind(configuration.GetSection(OpenF1Options.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        // AddExternalApi needs the policy at registration, before IOptions exists; the bound options above still validate these values at startup.
        var openF1 = configuration.GetSection(OpenF1Options.SectionName).Get<OpenF1Options>() ?? new OpenF1Options();
        var sources = configuration.GetSection(SourcesOptions.SectionName).Get<SourcesOptions>() ?? new SourcesOptions();

        services.AddExternalApi(
            ApiNames.OpenF1,
            openF1.ToPolicy(sources),
            (sp, client) => client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<OpenF1Options>>().Value.BaseUrl),
            classifier: _ => new OpenF1ClassificationHandler());
        services.AddSingleton(sp => new OpenF1Sessions(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<HybridCache>(),
            sp.GetRequiredService<IOptions<CacheOptions>>().Value));
        services.AddKeyedSingleton<ITrackDataSource, OpenF1TrackData>(ApiNames.OpenF1);
        services.AddSingleton<ITrackDataSource>(sp => new CachedTrackData(
            sp.GetRequiredKeyedService<ITrackDataSource>(ApiNames.OpenF1),
            sp.GetRequiredService<HybridCache>(),
            sp.GetRequiredService<IOptions<CacheOptions>>().Value));
        return services;
    }
}
