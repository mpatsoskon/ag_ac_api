namespace RaceAggregator.Application.Sources;

public enum SourceFailure
{
    LiveSessionLockout,
    RateLimited,
    Timeout,
    CircuitOpen,
    ProviderError,
}
