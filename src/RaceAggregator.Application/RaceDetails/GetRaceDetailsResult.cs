using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Application.RaceDetails;

public abstract record GetRaceDetailsResult
{
    public sealed record Ok(RaceRecord Record, IReadOnlyList<SectionStatus> Sources) : GetRaceDetailsResult;

    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : GetRaceDetailsResult;

    public sealed record NotFound(int Season, int Round) : GetRaceDetailsResult;

    public sealed record ResultsFailed(ResultsUnavailableException Failure) : GetRaceDetailsResult;
}
