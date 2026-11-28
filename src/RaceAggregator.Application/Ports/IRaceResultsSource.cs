namespace RaceAggregator.Application.Ports;

public interface IRaceResultsSource
{
    Task<Season> GetSeasonAsync(int season, CancellationToken ct);
}
