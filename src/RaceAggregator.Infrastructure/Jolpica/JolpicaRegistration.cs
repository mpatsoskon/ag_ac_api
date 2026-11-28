using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Ports;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Jolpica;

public static class JolpicaRegistration
{
    public static IServiceCollection AddJolpica(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SourcesOptions>().Bind(configuration.GetSection(SourcesOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<JolpicaOptions>().Bind(configuration.GetSection(JolpicaOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        services.AddSingleton(new ExternalApiName(ApiNames.Jolpica));
        services.AddHttpClient(ApiNames.Jolpica, (sp, client) =>
        {
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<JolpicaOptions>>().Value.BaseUrl);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                sp.GetRequiredService<IOptions<SourcesOptions>>().Value.UserAgent);
        });
        services.AddKeyedSingleton<IRaceResultsSource, JolpicaRaceResults>(ApiNames.Jolpica);
        return services;
    }
}
