using RaceAggregator.Application.Ports;

namespace RaceAggregator.Application.Sources;

public sealed class FallbackRaceResults(IRaceResultsSource primary, IRaceResultsSource fallback, FallbackSettings settings)
{
    public async Task<Sourced<Season>> GetSeasonAsync(int season, CancellationToken ct)
    {
        SourceUnavailableException primaryFailure;
        try
        {
            var result = await primary.GetSeasonAsync(season, ct);
            if (!result.Races.IsEmpty)
            {
                return new Sourced<Season>(result, settings.PrimaryProvider, DataOrigin.Primary, null);
            }

            primaryFailure = new SourceUnavailableException(settings.PrimaryProvider, SourceFailure.ProviderError, "empty season");
        }
        catch (SourceUnavailableException ex)
        {
            primaryFailure = ex;
        }

        if (season < settings.FallbackFirstSeason)
        {
            throw new ResultsUnavailableException([primaryFailure], settings);
        }

        try
        {
            var result = await fallback.GetSeasonAsync(season, ct);
            return new Sourced<Season>(result, settings.FallbackProvider, DataOrigin.Fallback, primaryFailure);
        }
        catch (SourceUnavailableException ex)
        {
            throw new ResultsUnavailableException([primaryFailure, ex], settings);
        }
    }
}
