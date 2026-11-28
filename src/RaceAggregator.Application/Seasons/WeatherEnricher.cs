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
        using var slots = new SemaphoreSlim(settings.MaxConcurrency);
        try
        {
            await Task.WhenAll(races.Select(race => FetchAsync(race, slots, fetched, cancellation)));
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            // WhenAll returns only once every fetch has ended, so nothing writes to the dictionary any more.
            var finished = fetched.ToArray();
            return finished.Length == 0
                ? Without(SectionState.Unavailable, SourceFailureText.Describe(SourceFailure.Timeout))
                : With(SectionState.Partial, SourceFailureText.Describe(SourceFailure.Timeout), finished);
        }

        var failed = races.Count - fetched.Count;
        var detail = $"weather fetch failed for {failed} of {races.Count} races";
        return failed switch
        {
            0 => With(SectionState.Ok, null, fetched.ToArray()),
            _ when fetched.IsEmpty => Without(SectionState.Unavailable, detail),
            _ => With(SectionState.Partial, detail, fetched.ToArray()),
        };
    }

    private async Task FetchAsync(
        Race race,
        SemaphoreSlim slots,
        ConcurrentDictionary<int, ImmutableArray<HourlyReading>> fetched,
        CancellationToken cancellation)
    {
        await slots.WaitAsync(cancellation);
        try
        {
            var day = DateOnly.FromDateTime(race.ScheduledStart.UtcDateTime);
            fetched[race.Round] = await weather.GetHourlyAsync(race.Circuit.Location!, day.AddDays(-1), day.AddDays(1), cancellation);
        }
        catch (SourceUnavailableException)
        {
            // This race has no weather; the others carry on.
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
