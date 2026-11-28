namespace RaceAggregator.Application.Sources;

public static class SourceFailureText
{
    public static string Describe(SourceFailure failure) => failure switch
    {
        SourceFailure.LiveSessionLockout => "live session lockout",
        SourceFailure.RateLimited => "rate limited",
        SourceFailure.Timeout => "timeout",
        SourceFailure.CircuitOpen => "circuit open",
        SourceFailure.ProviderError => "provider error",
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, null),
    };
}
