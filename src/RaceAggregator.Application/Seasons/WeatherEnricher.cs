using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Application.Seasons;

public sealed record WeatherSettings(int MaxConcurrency, TimeSpan TimeLimit);

/// <summary>Gives each race the hourly weather readings for the UTC days around its scheduled start.</summary>
public sealed class WeatherEnricher(IWeatherSource weather, WeatherSettings settings) : IRaceEnricher
{
    public string Section => "weather";

    public string Provider => "open-meteo";

    public TimeSpan TimeLimit => settings.TimeLimit;

    public async Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation)
    {
        var races = (await context.Races).Value.Races
            .Where(race => context.OnlyRound is null || race.Round == context.OnlyRound)
            .Where(race => race.Circuit.Location is not null)
            .ToList();
        if (races.Count == 0)
        {
            return Without(SectionState.Unavailable, "no circuit coordinates");
        }

        var fetched = new ConcurrentDictionary<int, ImmutableArray<HourlyReading>>();
        var failures = new ConcurrentDictionary<int, SourceFailure>();
        using var slots = new SemaphoreSlim(settings.MaxConcurrency);
        try
        {
            await Task.WhenAll(races.Select(race => FetchAsync(race, slots, fetched, failures, cancellation)));
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            // WhenAll returns only once every fetch has ended, so nothing writes to the dictionary any more.
            var finished = fetched.ToArray();
            return finished.Length == 0
                ? Without(SectionState.Unavailable, SourceFailureText.Describe(SourceFailure.Timeout))
                : With(SectionState.Partial, SourceFailureText.Describe(SourceFailure.Timeout), finished);
        }

        if (failures.IsEmpty)
        {
            return With(SectionState.Ok, null, fetched.ToArray());
        }

        if (fetched.IsEmpty)
        {
            var classes = failures.Values.Distinct().ToList();
            return Without(SectionState.Unavailable,
                SourceFailureText.Describe(classes.Count == 1 ? classes[0] : SourceFailure.ProviderError));
        }

        return With(SectionState.Partial, $"weather fetch failed for {failures.Count} of {races.Count} races", fetched.ToArray());
    }

    private async Task FetchAsync(
        Race race,
        SemaphoreSlim slots,
        ConcurrentDictionary<int, ImmutableArray<HourlyReading>> fetched,
        ConcurrentDictionary<int, SourceFailure> failures,
        CancellationToken cancellation)
    {
        await slots.WaitAsync(cancellation);
        try
        {
            var day = DateOnly.FromDateTime(race.ScheduledStart.UtcDateTime);
            fetched[race.Round] = await weather.GetHourlyAsync(race.Circuit.Location!, day.AddDays(-1), day.AddDays(1), cancellation);
        }
        catch (SourceUnavailableException ex)
        {
            // This race has no weather; the others carry on.
            failures[race.Round] = ex.Failure;
        }
        finally
        {
            slots.Release();
        }
    }

    private Enrichment With(SectionState state, string? detail, KeyValuePair<int, ImmutableArray<HourlyReading>>[] finished) => new(
        new SectionStatus(Section, Provider, null, state, detail),
        finished.ToDictionary(
            entry => entry.Key,
            entry => (Action<RaceRecordBuilder>)(builder => builder.Hourly = entry.Value)));

    private Enrichment Without(SectionState state, string detail) => new(
        new SectionStatus(Section, Provider, null, state, detail),
        ReadOnlyDictionary<int, Action<RaceRecordBuilder>>.Empty);
}
