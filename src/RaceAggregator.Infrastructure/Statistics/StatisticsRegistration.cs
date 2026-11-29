using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Anomalies;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Statistics;

public static class StatisticsRegistration
{
    public static IServiceCollection AddStatistics(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RequestStatisticsOptions>().Bind(configuration.GetSection(RequestStatisticsOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IRequestStatisticsStore>(sp =>
        {
            var configured = sp.GetRequiredService<IOptions<RequestStatisticsOptions>>().Value;
            var windowMinutes = sp.GetRequiredService<IOptions<AnomalyMonitorOptions>>().Value.WindowMinutes;
            var store = new InMemoryRequestStatisticsStore(
                sp.GetRequiredService<TimeProvider>(),
                new StatisticsOptions(new BucketThresholds(configured.FastBelowMs, configured.SlowAboveMs), windowMinutes));
            foreach (var api in sp.GetServices<ExternalApiName>())
            {
                store.Register(api.Value);
            }

            return store;
        });
        return services;
    }
}
