using System.ComponentModel;
using RaceAggregator.Application.RaceDetails;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Records;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Api.Contracts;

/// <summary>One Grand Prix in full: every field of a list item, then the classification and the race-control events.</summary>
public sealed record RaceDetailsResponse(
    int Round,
    string Name,
    [property: Description("The real start when OpenF1's chequered flag gives it, otherwise the scheduled start (UTC).")]
    DateTime Start,
    DateTime ScheduledStart,
    CircuitResponse Circuit,
    WinnerResponse? Winner,
    [property: Description("The car that started first after grid penalties, which isn't always the fastest qualifier.")]
    DriverResponse? FirstOnGrid,
    BiggestGainResponse? BiggestGain,
    [property: Description("The mean number of places finishers moved between grid and finish.")]
    double? AveragePlacesMoved,
    int Retirements,
    TrackDetailsResponse? Track,
    WeatherDetailsResponse? Weather,
    ConditionsResponse? Conditions,
    ArticleResponse? Article,
    [property: Description("One entry per driver in finishing order, unclassified drivers last.")]
    IReadOnlyList<ClassificationEntry> Classification,
    [property: Description("Safety cars, virtual safety cars and red flags inside the race window; empty without track data.")]
    IReadOnlyList<RaceControlEventResponse> RaceControl,
    IReadOnlyList<SourceResponse> Sources)
{
    public static RaceDetailsResponse From(GetRaceDetailsResult.Ok result)
    {
        var record = result.Record;
        var item = RaceItem.From(record);
        // By reference: the gains hold the results' own instances, and two equal rows from the provider would collide by value.
        var gains = record.Summary.Gains.ToDictionary<RaceResult, PlacesGained>(gain => gain.Result, ReferenceEqualityComparer.Instance);
        return new RaceDetailsResponse(
            item.Round,
            item.Name,
            item.Start,
            item.ScheduledStart,
            item.Circuit,
            item.Winner,
            item.FirstOnGrid,
            item.BiggestGain,
            item.AveragePlacesMoved,
            item.Retirements,
            record.Track is { } track ? TrackDetailsResponse.From(item.Track!, track) : null,
            record.Weather is not null ? WeatherDetailsResponse.From(item.Weather!, record) : null,
            item.Conditions,
            item.Article,
            // OrderBy is stable, so unclassified drivers keep their source order.
            [.. record.Race.Results
                .OrderBy(r => r.Position is null)
                .ThenBy(r => r.Position)
                .Select(r => ClassificationEntry.From(r, gains.GetValueOrDefault(r)))],
            [.. record.Track?.Events.Select(RaceControlEventResponse.From) ?? []],
            [.. result.Sources.Select(SourceResponse.From)]);
    }
}

public sealed record ClassificationEntry(
    [property: Description("Null when the driver wasn't classified, or was disqualified.")]
    int? Position,
    [property: Description("Jolpica's position text, such as 1, R, D or W; on the OpenF1 fallback, the position or R, D or W.")]
    string PositionText,
    ClassifiedDriverResponse Driver,
    string Team,
    int? Grid,
    [property: Description("True when the car started from the pit lane (grid 0).")]
    bool PitLaneStart,
    [property: Description("Effective grid minus finishing position; null for a driver who didn't finish or whose grid is unknown.")]
    int? PlacesGained,
    Outcome Outcome,
    string? Status,
    int Laps)
{
    public static ClassificationEntry From(RaceResult result, PlacesGained? gain) => new(
        result.Position,
        result.PositionText,
        new ClassifiedDriverResponse(result.Driver.Code, result.Driver.Name),
        result.Team,
        result.Grid,
        result.Grid == 0 && result.Outcome != Outcome.DidNotStart,
        gain?.Gained,
        result.Outcome,
        result.Status,
        result.Laps);
}

public sealed record ClassifiedDriverResponse(string? Code, string Name);

public sealed record RaceControlEventResponse(DateTime Time, int? Lap, RaceControlKind Kind, string Message)
{
    public static RaceControlEventResponse From(RaceControlEvent raceControlEvent) =>
        new(ContractValues.Time(raceControlEvent.Time), raceControlEvent.Lap, raceControlEvent.Kind, raceControlEvent.Message);
}

public sealed record TrackDetailsResponse(
    double? RainShare,
    int SafetyCars,
    int VirtualSafetyCars,
    int RedFlags,
    int RainReadings,
    int Readings,
    DateTime? FirstRainAt,
    DateTime? LastRainAt)
{
    public static TrackDetailsResponse From(TrackResponse summary, TrackMetrics track) => new(
        summary.RainShare,
        summary.SafetyCars,
        summary.VirtualSafetyCars,
        summary.RedFlags,
        track.RainReadings,
        track.Readings,
        track.FirstRainAt is { } first ? ContractValues.Time(first) : null,
        track.LastRainAt is { } last ? ContractValues.Time(last) : null);
}

public sealed record WeatherDetailsResponse(
    double? TemperatureC,
    double? PrecipitationMm,
    double? MaxWindKmh,
    double? MaxGustKmh,
    [property: Description("Readings from one hour before the race start to one hour after its end.")]
    IReadOnlyList<HourlyReadingResponse> Hourly)
{
    public static WeatherDetailsResponse From(WeatherResponse summary, RaceRecord record) => new(
        summary.TemperatureC,
        summary.PrecipitationMm,
        summary.MaxWindKmh,
        summary.MaxGustKmh,
        [.. WeatherCalculator.Hourly(record.Hourly, record.Window).Select(HourlyReadingResponse.From)]);
}

public sealed record HourlyReadingResponse(
    DateTime Time,
    double? TemperatureC,
    double? PrecipitationMm,
    double? WindKmh,
    double? GustKmh,
    int? WeatherCode)
{
    public static HourlyReadingResponse From(HourlyReading reading) => new(
        ContractValues.Time(reading.Time),
        ContractValues.Round2(reading.TemperatureC),
        ContractValues.Round2(reading.PrecipitationMm),
        ContractValues.Round2(reading.WindKmh),
        ContractValues.Round2(reading.GustKmh),
        reading.WeatherCode);
}
