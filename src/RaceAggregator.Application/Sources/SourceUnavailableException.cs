namespace RaceAggregator.Application.Sources;

public sealed class SourceUnavailableException(
    string provider,
    SourceFailure failure,
    string? detail = null,
    TimeSpan? retryAfter = null,
    Exception? inner = null)
    : Exception($"{provider}: {SourceFailureText.Describe(failure)}{(detail is null ? "" : $" ({detail})")}", inner)
{
    public string Provider { get; } = provider;

    public SourceFailure Failure { get; } = failure;

    public string? Detail { get; } = detail;

    public TimeSpan? RetryAfter { get; } = retryAfter;
}
