using System.Collections.Immutable;
using System.Globalization;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Races;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Jolpica;

internal static class JolpicaMapper
{
    public static Race MapRace(int season, int round, JolpicaRace race, IReadOnlyList<JolpicaResult> results)
    {
        var circuit = Required(race.Circuit, "Circuit");
        var location = circuit.Location;
        var mapped = results.Select(MapResult).ToImmutableArray();
        var winner = results.FirstOrDefault(r => r.Position == "1");

        return new Race(
            season,
            round,
            Required(race.RaceName, "raceName"),
            ParseStart(race),
            ParseRaceTime(winner?.Time?.Millis),
            new Circuit(
                Required(circuit.CircuitName, "circuitName"),
                Required(location?.Locality, "locality"),
                Required(location?.Country, "country"),
                ParseLocation(location)),
            ArticleTitles.FromUrl(Required(race.Url, "url")),
            mapped);
    }

    private static RaceResult MapResult(JolpicaResult result)
    {
        var driver = Required(result.Driver, "Driver");
        var positionText = Required(result.PositionText, "positionText");
        var status = Required(result.Status, "status");
        var laps = ParseInt(result.Laps, "laps");
        var outcome = Outcomes.FromJolpica(positionText, status, laps);

        return new RaceResult(
            new Driver(
                Required(driver.DriverId, "driverId"),
                driver.Code,
                $"{Required(driver.GivenName, "givenName")} {Required(driver.FamilyName, "familyName")}"),
            Required(result.Constructor?.Name, "Constructor.name"),
            Outcomes.JolpicaPosition(positionText, outcome),
            positionText,
            ParseInt(result.Grid, "grid"),
            outcome,
            status,
            laps);
    }

    private static DateTimeOffset ParseStart(JolpicaRace race)
    {
        var date = Required(race.Date, "date");
        var time = Required(race.Time, "time");
        return DateTimeOffset.TryParse($"{date}T{time}", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var start)
            ? start
            : throw Malformed("date/time");
    }

    private static TimeSpan? ParseRaceTime(string? millis) =>
        millis is not null
        && double.TryParse(millis, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? TimeSpan.FromMilliseconds(value)
            : null;

    private static GeoPoint? ParseLocation(JolpicaLocation? location) =>
        location is not null
        && double.TryParse(location.Lat, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
        && double.TryParse(location.Long, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)
            ? new GeoPoint(lat, lon)
            : null;

    private static int ParseInt(string? text, string field) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Malformed(field);

    private static T Required<T>(T? value, string field) where T : class =>
        value ?? throw Malformed(field);

    private static SourceUnavailableException Malformed(string field) =>
        new(ApiNames.Jolpica, SourceFailure.ProviderError, $"missing or malformed {field}");
}
