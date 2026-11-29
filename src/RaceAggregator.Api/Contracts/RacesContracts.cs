using System.ComponentModel;
using RaceAggregator.Application.Races;
using RaceAggregator.Domain.Comparison;
using RaceAggregator.Domain.Conditions;
using RaceAggregator.Domain.Records;

namespace RaceAggregator.Api.Contracts;

/// <summary>One page of a season's races, with the status of each data section.</summary>
public sealed record RacesResponse(
    int Season,
    IReadOnlyList<SourceResponse> Sources,
    WetVsDryResponse WetVsDry,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages,
    IReadOnlyList<RaceItem> Items,
    [property: Description("The season's Wikipedia article; null when it couldn't be fetched.")]
    SeasonArticleResponse? SeasonArticle)
{
    public static RacesResponse From(GetRacesResult.Ok result) => new(
        result.Season,
        [.. result.Sources.Select(SourceResponse.From)],
        WetVsDryResponse.From(result.Page.Comparison),
        result.Page.Page,
        result.Page.PageSize,
        result.Page.TotalItems,
        result.Page.TotalPages,
        [.. result.Page.Items.Select(RaceItem.From)],
        result.SeasonArticle is { } article ? new SeasonArticleResponse(article.Title, article.Summary, article.Url) : null);
}

/// <summary>The season's wet races compared with its dry races, over every race that matches the filters except <c>conditions</c>.</summary>
public sealed record WetVsDryResponse(
    [property: Description("Races with no wet or dry verdict; they are in neither group.")]
    int RacesWithoutConditions,
    GroupStatsResponse Wet,
    GroupStatsResponse Dry)
{
    public static WetVsDryResponse From(WetVsDry comparison) =>
        new(comparison.RacesWithoutConditions, GroupStatsResponse.From(comparison.Wet), GroupStatsResponse.From(comparison.Dry));
}

public sealed record GroupStatsResponse(
    int Races,
    double? AveragePlacesMoved,
    double? AverageRetirements,
    [property: Description("The share of races won by the car that started first.")]
    double? FirstOnGridWinRate,
    double? AverageWinnerGrid,
    [property: Description("Safety cars plus virtual safety cars per race, over the races with track data.")]
    double? AverageSafetyCarPeriods,
    int RacesWithTrackData,
    [property: Description("True when the group has fewer races than the configured small-sample threshold.")]
    bool SmallSample)
{
    public static GroupStatsResponse From(GroupStats stats) => new(
        stats.Races,
        ContractValues.Round2(stats.AveragePlacesMoved),
        ContractValues.Round2(stats.AverageRetirements),
        ContractValues.Round2(stats.FirstOnGridWinRate),
        ContractValues.Round2(stats.AverageWinnerGrid),
        ContractValues.Round2(stats.AverageSafetyCarPeriods),
        stats.RacesWithTrackData,
        stats.SmallSample);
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
            ContractValues.Time(record.Window.Start),
            ContractValues.Time(race.ScheduledStart),
            new CircuitResponse(race.Circuit.Name, race.Circuit.Locality, race.Circuit.Country),
            summary.Winner is { } winner
                ? new WinnerResponse(winner.Driver.Code, winner.Driver.Name, winner.Team, summary.WinnerEffectiveGrid)
                : null,
            summary.FirstOnGrid is { } first ? new DriverResponse(first.Driver.Code, first.Driver.Name, first.Team) : null,
            summary.BiggestGain is { } gain
                ? new BiggestGainResponse(gain.Result.Driver.Code, gain.Result.Driver.Name, gain.EffectiveGrid,
                    gain.Result.Position!.Value, gain.Gained)
                : null,
            ContractValues.Round2(summary.AveragePlacesMoved),
            summary.Retirements,
            record.Track is { } track
                ? new TrackResponse(ContractValues.Round2(track.RainShare), track.SafetyCars, track.VirtualSafetyCars, track.RedFlags)
                : null,
            record.Weather is { } weather
                ? new WeatherResponse(ContractValues.Round2(weather.TemperatureC), ContractValues.Round2(weather.PrecipitationMm),
                    ContractValues.Round2(weather.MaxWindKmh), ContractValues.Round2(weather.MaxGustKmh))
                : null,
            record.Conditions is { } conditions
                ? new ConditionsResponse(conditions.Value, conditions.Basis, conditions.TrackSensor, conditions.WeatherModel)
                : null,
            record.Article is { } article
                ? new ArticleResponse(article.Title, article.Summary, article.Url, article.ThumbnailUrl)
                : null);
    }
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

public sealed record SeasonArticleResponse(string Title, string? Summary, string Url);
