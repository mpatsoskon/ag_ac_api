using RaceAggregator.Application.Sources;

namespace RaceAggregator.Infrastructure.Http;

public sealed class ClassifiedProviderException(SourceFailure failure, string message) : Exception(message)
{
    public SourceFailure Failure { get; } = failure;
}
