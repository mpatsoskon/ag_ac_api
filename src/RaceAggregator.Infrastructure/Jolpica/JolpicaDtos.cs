namespace RaceAggregator.Infrastructure.Jolpica;

internal sealed record JolpicaResponse(JolpicaData? MrData);

internal sealed record JolpicaData(string? Total, JolpicaRaceTable? RaceTable);

internal sealed record JolpicaRaceTable(List<JolpicaRace>? Races);

internal sealed record JolpicaRace(
    string? Round,
    string? Url,
    string? RaceName,
    string? Date,
    string? Time,
    JolpicaCircuit? Circuit,
    List<JolpicaResult>? Results);

internal sealed record JolpicaCircuit(string? CircuitName, JolpicaLocation? Location);

internal sealed record JolpicaLocation(string? Lat, string? Long, string? Locality, string? Country);

internal sealed record JolpicaResult(
    string? Position,
    string? PositionText,
    JolpicaDriver? Driver,
    JolpicaConstructor? Constructor,
    string? Grid,
    string? Laps,
    string? Status,
    JolpicaTime? Time);

internal sealed record JolpicaDriver(string? DriverId, string? Code, string? GivenName, string? FamilyName);

internal sealed record JolpicaConstructor(string? Name);

internal sealed record JolpicaTime(string? Millis);
