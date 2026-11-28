namespace RaceAggregator.Application.Seasons;

public interface IRaceEnricher
{
    string Section { get; }

    string Provider { get; }

    /// <summary>Counted from when the season's races arrive, not from when the enricher starts.</summary>
    TimeSpan TimeLimit { get; }

    Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation);
}
