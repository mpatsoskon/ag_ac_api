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

        // AddExternalApi needs the policy at registration, before IOptions exists; the bound options above still validate these values at startup.
        var jolpica = configuration.GetSection(JolpicaOptions.SectionName).Get<JolpicaOptions>() ?? new JolpicaOptions();
        var sources = configuration.GetSection(SourcesOptions.SectionName).Get<SourcesOptions>() ?? new SourcesOptions();

        services.AddExternalApi(ApiNames.Jolpica, jolpica.ToPolicy(sources), (sp, client) =>
            client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<JolpicaOptions>>().Value.BaseUrl));
        services.AddKeyedSingleton<IRaceResultsSource, JolpicaRaceResults>(ApiNames.Jolpica);
        return services;
    }
}
