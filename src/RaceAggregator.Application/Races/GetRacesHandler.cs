using System.Collections.Immutable;
using System.Globalization;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Application.Races;

public sealed class GetRacesHandler(SeasonLoader loader, IArticleSource articles, TimeProvider time, RacesSettings settings)
{
    public async Task<GetRacesResult> HandleAsync(GetRacesQuery query, CancellationToken ct)
    {
        var todayUtc = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var (request, errors) = RacesRequestParser.Parse(query, todayUtc, settings.MinSeason);
        if (request is null)
        {
            return new GetRacesResult.Invalid(errors);
        }

        // The season article and the search don't need the races, so they start alongside them.
        var loading = loader.LoadAsync(request.Season, onlyRound: null, ct);
        using var wikipedia = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var seasonArticle = articles.GetPageAsync(
            request.Season,
            string.Create(CultureInfo.InvariantCulture, $"{request.Season} Formula One World Championship"),
            wikipedia.Token);
        var search = request.Term is null ? null : articles.SearchSeasonRacesAsync(request.Season, request.Term, wikipedia.Token);
        Task[] calls = search is null ? [seasonArticle] : [seasonArticle, search];
        var started = Task.WhenAll(calls);

        SeasonLoad load;
        try
        {
            load = await loading;
        }
        catch (ResultsUnavailableException failure)
        {
            await StopAsync();
            return new GetRacesResult.ResultsFailed(failure);
        }
        catch
        {
            await StopAsync();
            throw;
        }

        await started.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        ct.ThrowIfCancellationRequested();

        var sources = load.Sources;
        Article? article = null;
        try
        {
            article = await seasonArticle;
        }
        catch (SourceUnavailableException)
        {
            sources = [.. sources.Select(source => source is { Section: "articles", Status: SectionState.Ok }
                ? source with { Status = SectionState.Partial, Detail = "season article unavailable" }
                : source)];
        }

        IReadOnlyList<int>? rankedRounds = null;
        if (search is not null)
        {
            ImmutableArray<string> hits;
            try
            {
                hits = await search;
            }
            catch (SourceUnavailableException failure)
            {
                return new GetRacesResult.SearchFailed(failure);
            }

            rankedRounds = ArticleTitles.MatchHits(hits, RoundsByTitle(load.Races));
            sources = [.. sources, new SectionStatus("search", "wikipedia", null, SectionState.Ok, null)];
        }

        return new GetRacesResult.Ok(
            load.Season,
            RaceListing.Build(load.Races, request, rankedRounds, settings.SmallSampleBelow),
            sources,
            article);

        async Task StopAsync()
        {
            await wikipedia.CancelAsync();
            await started.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    // A race whose page batch failed, or that has no article, is matched by its normalised request title.
    private static Dictionary<string, int> RoundsByTitle(IReadOnlyList<RaceRecord> records)
    {
        var rounds = new Dictionary<string, int>();
        foreach (var record in records)
        {
            rounds.TryAdd(record.Article?.Title ?? ArticleTitles.Normalize(record.Race.ArticleTitle), record.Race.Round);
        }

        return rounds;
    }
}
