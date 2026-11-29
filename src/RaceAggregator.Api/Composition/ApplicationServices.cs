using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.RaceDetails;
using RaceAggregator.Application.Races;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Windows;
using RaceAggregator.Infrastructure.OpenF1;
using RaceAggregator.Infrastructure.OpenMeteo;

namespace RaceAggregator.Api.Composition;

public static class ApplicationServices
{
    // São Paulo 2024 started 90 minutes before Jolpica's time and Las Vegas 2024's Jolpica date is a day off;
    // races are at least a week apart, so 48 hours never reaches another race's session.
    private static readonly TimeSpan TrackMatchTolerance = TimeSpan.FromHours(48);

    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SeasonsOptions>().Bind(configuration.GetSection(SeasonsOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ConditionsOptions>().Bind(configuration.GetSection(ConditionsOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<EnrichmentOptions>().Bind(configuration.GetSection(EnrichmentOptions.SectionName))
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
        services.AddSingleton(sp => new TrackSettings(
            sp.GetRequiredService<IOptions<OpenF1Options>>().Value.FirstSeason,
            TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<EnrichmentOptions>>().Value.TrackTimeLimitSeconds),
            TrackMatchTolerance));
        services.AddSingleton<IRaceEnricher, TrackEnricher>();
        services.AddSingleton(sp => new WeatherSettings(
            sp.GetRequiredService<IOptions<OpenMeteoOptions>>().Value.MaxConcurrency,
            TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<EnrichmentOptions>>().Value.WeatherTimeLimitSeconds)));
        services.AddSingleton<IRaceEnricher, WeatherEnricher>();
        services.AddSingleton(sp => new ArticlesSettings(
            TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<EnrichmentOptions>>().Value.ArticlesTimeLimitSeconds)));
        services.AddSingleton<IRaceEnricher, ArticlesEnricher>();
        services.AddSingleton<SeasonLoader>();
        services.AddSingleton<GetRacesHandler>();
        services.AddSingleton<GetRaceDetailsHandler>();
        return services;
    }
}
