using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Application.Races;

public sealed class GetRacesHandler(SeasonLoader loader, TimeProvider time, RacesSettings settings)
{
    public async Task<GetRacesResult> HandleAsync(GetRacesQuery query, CancellationToken ct)
    {
        var todayUtc = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var (request, errors) = RacesRequestParser.Parse(query, todayUtc, settings.MinSeason);
        if (request is null)
        {
            return new GetRacesResult.Invalid(errors);
        }

        SeasonLoad load;
        try
        {
            load = await loader.LoadAsync(request.Season, onlyRound: null, ct);
        }
        catch (ResultsUnavailableException failure)
        {
            return new GetRacesResult.ResultsFailed(failure);
        }

        return new GetRacesResult.Ok(
            load.Season,
            RaceListing.Build(load.Races, request, rankedRounds: null, settings.SmallSampleBelow),
            load.Sources,
            SeasonArticle: null);
    }
}
