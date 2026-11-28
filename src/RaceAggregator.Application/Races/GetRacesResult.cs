using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Application.Races;

public abstract record GetRacesResult
{
    public sealed record Ok(int Season, RacesPage Page, IReadOnlyList<SectionStatus> Sources, Article? SeasonArticle) : GetRacesResult;

    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : GetRacesResult;

    public sealed record ResultsFailed(ResultsUnavailableException Failure) : GetRacesResult;

    public sealed record SearchFailed(SourceUnavailableException Failure) : GetRacesResult;
}
