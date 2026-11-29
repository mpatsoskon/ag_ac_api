using System.Globalization;
using System.Text.Json;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Races;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenF1;

/// <summary>A season's races and results from OpenF1, which stands in for Jolpica when it fails.</summary>
public sealed class OpenF1RaceResults(IHttpClientFactory http, OpenF1Sessions sessions) : IRaceResultsSource
{
    public async Task<Season> GetSeasonAsync(int season, CancellationToken ct)
    {
        var all = await sessions.GetAsync(season, ct);
        if (!all.Any(IsRace))
        {
            throw EmptySeason();
        }

        // Keys are not in date order, so each range runs from the season's lowest key to its highest;
        // the rows of other sessions and meetings are dropped by key.
        var sessionKeys = string.Create(CultureInfo.InvariantCulture,
            $"session_key>={all.Min(session => session.SessionKey)}&session_key<={all.Max(session => session.SessionKey)}");
        var meetingKeys = string.Create(CultureInfo.InvariantCulture,
            $"meeting_key>={all.Min(session => session.MeetingKey)}&meeting_key<={all.Max(session => session.MeetingKey)}");
        var client = http.CreateClient(ApiNames.OpenF1);
        var meetingRows = client.GetJsonAsync<List<OpenF1MeetingRow>>(
            string.Create(CultureInfo.InvariantCulture, $"meetings?year={season}"), ApiNames.OpenF1, ct);
        var resultRows = client.GetJsonAsync<List<OpenF1ResultRow>>($"session_result?{sessionKeys}", ApiNames.OpenF1, ct);
        var gridRows = client.GetJsonAsync<List<OpenF1GridRow>>($"starting_grid?{meetingKeys}", ApiNames.OpenF1, ct);
        var driverRows = client.GetJsonAsync<List<OpenF1DriverRow>>($"drivers?{sessionKeys}", ApiNames.OpenF1, ct);
        await Task.WhenAll(meetingRows, resultRows, gridRows, driverRows);

        var meetings = (await meetingRows).ToLookup(meeting => meeting.MeetingKey);
        var results = (await resultRows).ToLookup(result => result.SessionKey);
        var drivers = (await driverRows).ToLookup(driver => (driver.SessionKey, driver.DriverNumber));
        // A meeting with a sprint has two grids; the Grand Prix starts from the Qualifying session's.
        var qualifying = all.Where(session => session.SessionName == "Qualifying").Select(session => session.SessionKey).ToHashSet();
        var grids = (await gridRows)
            .Where(grid => qualifying.Contains(grid.SessionKey))
            .ToLookup(grid => (grid.MeetingKey, grid.DriverNumber), grid => (int?)grid.Position);

        // OpenF1 still lists called-off races; dropping them before numbering keeps the rounds in step with Jolpica's.
        var held = all
            .Where(session => IsRace(session)
                && !meetings[session.MeetingKey].Any(meeting => meeting.IsCancelled)
                && results[session.SessionKey].Any())
            .OrderBy(session => session.DateStart)
            .ToList();
        if (held.Count == 0)
        {
            throw EmptySeason();
        }

        return new Season(season, [.. held.Select((race, index) => MapRace(race, index + 1))]);

        Race MapRace(OpenF1Session race, int round)
        {
            var name = Required(meetings[race.MeetingKey].FirstOrDefault()?.MeetingName, "meeting_name");
            var mapped = results[race.SessionKey].Select(row => (Row: row, Result: MapResult(race, row))).ToList();
            var winner = mapped.Where(entry => entry.Result.Position == 1).Select(entry => entry.Row).FirstOrDefault();
            return new Race(
                season,
                round,
                name,
                race.DateStart,
                winner?.Duration is { ValueKind: JsonValueKind.Number } duration ? TimeSpan.FromSeconds(duration.GetDouble()) : null,
                new Circuit(race.CircuitShortName, race.Location, race.CountryName, null),
                ArticleTitles.Normalize(string.Create(CultureInfo.InvariantCulture, $"{season} {name}")),
                [.. mapped.Select(entry => entry.Result)]);
        }

        RaceResult MapResult(OpenF1Session race, OpenF1ResultRow row)
        {
            var driver = drivers[(row.SessionKey, row.DriverNumber)].FirstOrDefault() ?? throw Malformed("drivers");
            var outcome = Outcomes.FromOpenF1(row.Dsq, row.Dns, row.Dnf, row.Position);
            // The winner is the result in position 1, so a disqualified driver keeps no position.
            var position = outcome == Outcome.Disqualified ? null : row.Position;
            return new RaceResult(
                new Driver(
                    row.DriverNumber.ToString(CultureInfo.InvariantCulture),
                    driver.NameAcronym,
                    $"{Required(driver.FirstName, "first_name")} {Required(driver.LastName, "last_name")}"),
                Required(driver.TeamName, "team_name"),
                position,
                // As in Jolpica, a car classified after retiring shows its position rather than R.
                position?.ToString(CultureInfo.InvariantCulture) ?? outcome switch
                {
                    Outcome.Disqualified => "D",
                    Outcome.DidNotStart => "W",
                    _ => "R",
                },
                grids[(race.MeetingKey, row.DriverNumber)].FirstOrDefault(),
                outcome,
                null,
                row.NumberOfLaps ?? 0);
        }
    }

    private static bool IsRace(OpenF1Session session) => session.SessionName == "Race" && !session.IsCancelled;

    // Only completed seasons are requested, so a season without a held race is a fault upstream; failing keeps it out of the cache.
    private static SourceUnavailableException EmptySeason() => new(ApiNames.OpenF1, SourceFailure.ProviderError, "empty season");

    private static string Required(string? value, string field) => value ?? throw Malformed(field);

    private static SourceUnavailableException Malformed(string field) =>
        new(ApiNames.OpenF1, SourceFailure.ProviderError, $"malformed response: {field}");
}
