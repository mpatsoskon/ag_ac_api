using System.Globalization;
using RaceAggregator.Application.Races;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Application.RaceDetails;

public sealed class GetRaceDetailsHandler(SeasonLoader loader, TimeProvider time, RacesSettings settings)
{
    private const int MaxRound = 30;

    public async Task<GetRaceDetailsResult> HandleAsync(int season, int round, CancellationToken ct)
    {
        var todayUtc = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var errors = new Dictionary<string, string[]>();
        if (CompletedSeasons.Check(season, todayUtc, settings.MinSeason) is { } seasonError)
        {
            errors["season"] = [seasonError];
        }

        if (round is < 1 or > MaxRound)
        {
            errors["round"] = [string.Create(CultureInfo.InvariantCulture, $"round must be between 1 and {MaxRound}.")];
        }

        if (errors.Count > 0)
        {
            return new GetRaceDetailsResult.Invalid(errors);
        }

        SeasonLoad load;
        try
        {
            load = await loader.LoadAsync(season, round, ct);
        }
        catch (ResultsUnavailableException failure)
        {
            return new GetRaceDetailsResult.ResultsFailed(failure);
        }

        return load.Races.Count == 0
            ? new GetRaceDetailsResult.NotFound(season, round)
            : new GetRaceDetailsResult.Ok(load.Races[0], load.Sources);
    }
}
