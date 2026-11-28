namespace RaceAggregator.Application.Sources;

public sealed class ResultsUnavailableException(IReadOnlyList<SourceUnavailableException> failures, FallbackSettings names)
    : Exception("No race results source is available.")
{
    public IReadOnlyList<SourceUnavailableException> Failures { get; } = failures;

    public TimeSpan? RetryAfter { get; } = failures.Select(f => f.RetryAfter).FirstOrDefault(r => r is not null);

    public string Describe() => string.Join("; ", Failures.Select(f =>
    {
        var label = f.Provider == names.FallbackProvider
            ? $"{names.FallbackDisplayName} (fallback)"
            : names.PrimaryDisplayName;
        return $"{label}: {SourceFailureText.Describe(f.Failure)}";
    }));
}
