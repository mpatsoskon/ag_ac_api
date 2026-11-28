using System.ComponentModel;
using RaceAggregator.Application.Races;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Api.Contracts;

/// <summary>One page of a season's races, with the status of each data section.</summary>
public sealed record RacesResponse(
    int Season,
    IReadOnlyList<SourceResponse> Sources,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages,
    IReadOnlyList<RaceItem> Items)
{
    public static RacesResponse From(GetRacesResult.Ok result) => new(
        result.Season,
        [.. result.Sources.Select(SourceResponse.From)],
        result.Page.Page,
        result.Page.PageSize,
        result.Page.TotalItems,
        result.Page.TotalPages,
        [.. result.Page.Items.Select(RaceItem.From)]);
}

/// <summary>One Grand Prix: its result, and the track, weather, conditions and article where available.</summary>
public sealed record RaceItem(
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
    TrackResponse? Track,
    WeatherResponse? Weather,
    ConditionsResponse? Conditions,
    ArticleResponse? Article)
{
    public static RaceItem From(RaceRecord record)
    {
        var race = record.Race;
        var summary = record.Summary;
        return new RaceItem(
            race.Round,
            race.Name,
            ContractTime(record.Window.Start),
            ContractTime(race.ScheduledStart),
            new CircuitResponse(race.Circuit.Name, race.Circuit.Locality, race.Circuit.Country),
            summary.Winner is { } winner
                ? new WinnerResponse(winner.Driver.Code, winner.Driver.Name, winner.Team, summary.WinnerEffectiveGrid)
                : null,
            summary.FirstOnGrid is { } first ? new DriverResponse(first.Driver.Code, first.Driver.Name, first.Team) : null,
            summary.BiggestGain is { } gain
                ? new BiggestGainResponse(gain.Result.Driver.Code, gain.Result.Driver.Name, gain.EffectiveGrid,
                    gain.Result.Position!.Value, gain.Gained)
                : null,
            Round2(summary.AveragePlacesMoved),
            summary.Retirements,
            record.Track is { } track
                ? new TrackResponse(Round2(track.RainShare), track.SafetyCars, track.VirtualSafetyCars, track.RedFlags)
                : null,
            record.Weather is { } weather
                ? new WeatherResponse(Round2(weather.TemperatureC), Round2(weather.PrecipitationMm),
                    Round2(weather.MaxWindKmh), Round2(weather.MaxGustKmh))
                : null,
            record.Conditions is { } conditions
                ? new ConditionsResponse(conditions.Value, conditions.Basis, conditions.TrackSensor, conditions.WeatherModel)
                : null,
            record.Article is { } article
                ? new ArticleResponse(article.Title, article.Summary, article.Url, article.ThumbnailUrl)
                : null);
    }

    // Whole seconds in UTC, which System.Text.Json writes as e.g. 2024-11-03T15:49:58Z.
    private static DateTime ContractTime(DateTimeOffset value)
    {
        var ticks = value.UtcTicks + TimeSpan.TicksPerSecond / 2;
        return new DateTime(ticks - ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    private static double? Round2(double? value) =>
        value is null ? null : Math.Round(value.Value, 2, MidpointRounding.AwayFromZero);
}

public sealed record CircuitResponse(string Name, string Locality, string Country);

public sealed record WinnerResponse(
    string? Code,
    string Name,
    string Team,
    [property: Description("The winner's grid position after penalties; a pit-lane start counts behind every car that started.")]
    int? Grid);

public sealed record DriverResponse(string? Code, string Name, string Team);

public sealed record BiggestGainResponse(string? Code, string Name, int Grid, int Position, int PlacesGained);

public sealed record TrackResponse(double? RainShare, int SafetyCars, int VirtualSafetyCars, int RedFlags);

public sealed record WeatherResponse(double? TemperatureC, double? PrecipitationMm, double? MaxWindKmh, double? MaxGustKmh);

public sealed record ConditionsResponse(WetDry Value, ConditionsBasis Basis, WetDry? TrackSensor, WetDry? WeatherModel);

public sealed record ArticleResponse(string Title, string? Summary, string Url, string? ThumbnailUrl);
