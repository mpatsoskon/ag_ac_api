namespace RaceAggregator.Application.Ports;

public interface ITrackDataSource
{
    Task<SeasonTrackData> GetSeasonAsync(int season, CancellationToken ct);
}
