using System.Collections.ObjectModel;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Application.Seasons;

public sealed record ArticlesSettings(TimeSpan TimeLimit);

/// <summary>Gives each race the Wikipedia article its title resolves to, from one batch over the whole season.</summary>
public sealed class ArticlesEnricher(IArticleSource articles, ArticlesSettings settings) : IRaceEnricher
{
    public string Section => "articles";

    public string Provider => "wikipedia";

    public TimeSpan TimeLimit => settings.TimeLimit;

    public async Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation)
    {
        var season = (await context.Races).Value.Races;
        ArticleBatch batch;
        try
        {
            // Every race's title even for one round, so a race's detail shares the season's cached batch.
            batch = await articles.GetPagesAsync(
                context.Season, [.. season.Select(race => race.ArticleTitle).Distinct()], cancellation);
        }
        catch (SourceUnavailableException ex)
        {
            return Without(SectionState.Unavailable, SourceFailureText.Describe(ex.Failure));
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            return Without(SectionState.Unavailable, SourceFailureText.Describe(SourceFailure.Timeout));
        }

        var pages = batch.Pages.ToDictionary(page => page.RequestedTitle);
        var contributions = new Dictionary<int, Action<RaceRecordBuilder>>();
        var missing = 0;
        foreach (var race in season.Where(race => context.OnlyRound is null || race.Round == context.OnlyRound))
        {
            if (pages.GetValueOrDefault(race.ArticleTitle)?.Article is { } article)
            {
                contributions[race.Round] = builder => builder.Article = article;
            }
            else
            {
                missing++;
            }
        }

        var detail = missing == 0 ? null : $"no article for {missing} race{(missing == 1 ? "" : "s")}";
        return new Enrichment(new SectionStatus(Section, Provider, null, SectionState.Ok, detail), contributions);
    }

    private Enrichment Without(SectionState state, string detail) => new(
        new SectionStatus(Section, Provider, null, state, detail),
        ReadOnlyDictionary<int, Action<RaceRecordBuilder>>.Empty);
}
