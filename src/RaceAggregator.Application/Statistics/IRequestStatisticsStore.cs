namespace RaceAggregator.Application.Statistics;

public interface IRequestStatisticsStore
{
    void Register(string api);

    void Record(string api, TimeSpan duration, bool failed);

    RequestStatisticsSnapshot GetSnapshot();
}
