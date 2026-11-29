using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Anomalies;
using RaceAggregator.Infrastructure.Anomalies;
using RaceAggregator.Infrastructure.Auth;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.Jolpica;
using RaceAggregator.Infrastructure.OpenF1;
using RaceAggregator.Infrastructure.OpenMeteo;
using RaceAggregator.Infrastructure.Statistics;
using RaceAggregator.Infrastructure.Wikipedia;

namespace RaceAggregator.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.TryAddSingleton(environment);
        services.AddAuth(configuration, environment);
        services.AddOptions<SourcesOptions>().Bind(configuration.GetSection(SourcesOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<FaultInjectionOptions>().Bind(configuration.GetSection(FaultInjectionOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddJolpica(configuration);
        services.AddOpenF1(configuration);
        services.AddOpenMeteo(configuration);
        services.AddWikipedia(configuration);
        services.AddCaching(configuration);
        services.AddStatistics(configuration);
        services.AddOptions<AnomalyMonitorOptions>().Bind(configuration.GetSection(AnomalyMonitorOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton(sp =>
        {
            var anomaly = sp.GetRequiredService<IOptions<AnomalyMonitorOptions>>().Value;
            return new AnomalySettings(anomaly.Threshold, anomaly.MinRecentRequests, anomaly.MinBaselineRequests);
        });
        services.AddHostedService<AnomalyMonitor>();
        return services;
    }
}
