using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Races;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Api.Composition;

public static class ApplicationServices
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SeasonsOptions>().Bind(configuration.GetSection(SeasonsOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ConditionsOptions>().Bind(configuration.GetSection(ConditionsOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(sp => new RacesSettings(
            sp.GetRequiredService<IOptions<SeasonsOptions>>().Value.Min,
            sp.GetRequiredService<IOptions<ConditionsOptions>>().Value.SmallSampleBelow));
        services.AddSingleton(sp =>
        {
            var conditions = sp.GetRequiredService<IOptions<ConditionsOptions>>().Value;
            return new AssemblySettings(
                new WindowSettings(
                    TimeSpan.FromMinutes(conditions.MinWindowMinutes),
                    TimeSpan.FromMinutes(conditions.DefaultRaceMinutes)),
                new ConditionsThresholds(conditions.TrackWetMinShare, conditions.ModelWetMinMm));
        });
        services.AddSingleton<SeasonLoader>();
        services.AddSingleton<GetRacesHandler>();
        return services;
    }
}
