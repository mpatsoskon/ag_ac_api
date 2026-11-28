namespace RaceAggregator.Application.Races;

public enum SortField
{
    Date,
    Relevance,
    Rainfall,
    RainShare,
    PlacesMoved,
    Retirements,
    WinnerGrid,
    SafetyCarPeriods,
}

public sealed record SortSpec(SortField Field, bool Descending);
