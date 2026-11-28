using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Statistics;

public static class StatisticsRegistration
{
    public static IServiceCollection AddStatistics(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RequestStatisticsOptions>().Bind(configuration.GetSection(RequestStatisticsOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        var windowMinutes = configuration.GetValue<int?>("AnomalyDetection:WindowMinutes");
        if (windowMinutes is null or < 1 or > 60)
        {
            throw new InvalidOperationException(
                "AnomalyDetection:WindowMinutes must be set to a whole number of minutes between 1 and 60.");
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IRequestStatisticsStore>(sp =>
        {
            var configured = sp.GetRequiredService<IOptions<RequestStatisticsOptions>>().Value;
            var store = new InMemoryRequestStatisticsStore(
                sp.GetRequiredService<TimeProvider>(),
                new StatisticsOptions(new BucketThresholds(configured.FastBelowMs, configured.SlowAboveMs), windowMinutes.Value));
            foreach (var api in sp.GetServices<ExternalApiName>())
            {
                store.Register(api.Value);
            }

            return store;
        });
        return services;
    }
}
