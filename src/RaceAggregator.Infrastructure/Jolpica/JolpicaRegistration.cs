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
        services.AddOptions<JolpicaOptions>().Bind(configuration.GetSection(JolpicaOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        services.AddExternalApi(ApiNames.Jolpica, ConfiguredPolicy.Read<JolpicaOptions>(configuration, JolpicaOptions.SectionName), (sp, client) =>
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<JolpicaOptions>>().Value.BaseUrl));
        services.AddKeyedSingleton<IRaceResultsSource, JolpicaRaceResults>(ApiNames.Jolpica);
        return services;
    }
}
