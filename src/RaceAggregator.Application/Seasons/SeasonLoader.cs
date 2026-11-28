using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Application.Seasons;

public sealed class SeasonLoader(
    FallbackRaceResults results,
    IEnumerable<IRaceEnricher> enrichers,
    AssemblySettings assembly,
    TimeProvider time,
    ILogger<SeasonLoader> logger)
{
    public async Task<SeasonLoad> LoadAsync(int season, int? onlyRound, CancellationToken requestAborted)
    {
        var racesTask = results.GetSeasonAsync(season, requestAborted);
        var context = new EnrichmentContext(season, onlyRound, racesTask, requestAborted);
        var runs = enrichers.Select(enricher => Start(enricher, context)).ToList();
        var enriched = Task.WhenAll(runs.Select(run => (Task)run.Enrichment));
        try
        {
            Sourced<Season> races;
            try
            {
                races = await racesTask;
            }
            catch
            {
                foreach (var run in runs)
                {
                    run.Limit.Cancel();
                }

                await enriched.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            foreach (var run in runs)
            {
                run.Limit.CancelAfter(run.Enricher.TimeLimit);
            }

            await enriched.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            var sources = new List<SectionStatus> { RacesStatus(races) };
            var enrichments = new List<Enrichment>();
            ExceptionDispatchInfo? aborted = null;
            foreach (var run in runs)
            {
                try
                {
                    var enrichment = await run.Enrichment;
                    sources.Add(enrichment.Status with { Origin = null });
                    enrichments.Add(enrichment);
                }
                catch (OperationCanceledException ex) when (requestAborted.IsCancellationRequested)
                {
                    aborted ??= ExceptionDispatchInfo.Capture(ex);
                }
                catch (OperationCanceledException)
                {
                    sources.Add(Unavailable(run.Enricher, SourceFailure.Timeout));
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "The {Section} enricher failed", run.Enricher.Section);
                    sources.Add(Unavailable(run.Enricher, SourceFailure.ProviderError));
                }
            }

            aborted?.Throw();

            var builders = races.Value.Races
                .Where(race => onlyRound is null || race.Round == onlyRound)
                .Select(race => new RaceRecordBuilder(race))
                .ToList();
            foreach (var enrichment in enrichments)
            {
                foreach (var builder in builders)
                {
                    if (enrichment.Contributions.TryGetValue(builder.Race.Round, out var contribute))
                    {
                        contribute(builder);
                    }
                }
            }

            return new SeasonLoad(season, [.. builders.Select(builder => builder.Build(assembly))], sources);
        }
        finally
        {
            foreach (var run in runs)
            {
                run.Linked.Dispose();
                run.Limit.Dispose();
            }
        }
    }

    private EnricherRun Start(IRaceEnricher enricher, EnrichmentContext context)
    {
        // Only a source built with the TimeProvider uses it for CancelAfter; a linked source would arm a real timer.
        var limit = new CancellationTokenSource(Timeout.InfiniteTimeSpan, time);
        var linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, limit.Token);
        return new EnricherRun(enricher, limit, linked, EnrichAsync(enricher, context, linked.Token));
    }

    // An enricher that throws instead of returning a task then fails like one whose task faults: only its section empties.
    private static async Task<Enrichment> EnrichAsync(
        IRaceEnricher enricher, EnrichmentContext context, CancellationToken cancellation) =>
        await enricher.EnrichAsync(context, cancellation);

    private static SectionStatus RacesStatus(Sourced<Season> races) =>
        new("races", races.Provider, races.Origin, SectionState.Ok,
            races.Origin == DataOrigin.Fallback ? SourceFailureText.Describe(races.PrimaryFailure!.Failure) : null);

    private static SectionStatus Unavailable(IRaceEnricher enricher, SourceFailure failure) =>
        new(enricher.Section, enricher.Provider, null, SectionState.Unavailable, SourceFailureText.Describe(failure));

    private sealed record EnricherRun(
        IRaceEnricher Enricher,
        CancellationTokenSource Limit,
        CancellationTokenSource Linked,
        Task<Enrichment> Enrichment);
}
