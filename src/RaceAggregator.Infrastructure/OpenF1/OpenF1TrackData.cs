using System.Globalization;
using RaceAggregator.Application.Ports;
using RaceAggregator.Domain.Track;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenF1;

public sealed class OpenF1TrackData(IHttpClientFactory http, OpenF1Sessions sessions) : ITrackDataSource
{
    public async Task<SeasonTrackData> GetSeasonAsync(int season, CancellationToken ct)
    {
        var all = await sessions.GetAsync(season, ct);
        var races = all.Where(session => session.SessionName == "Race" && !session.IsCancelled).ToList();
        if (races.Count == 0)
        {
            return new SeasonTrackData(season, []);
        }

        // Session keys are not in date order, so the range runs from the season's lowest key to its highest;
        // the rows of other sessions are dropped by key.
        var keys = string.Create(CultureInfo.InvariantCulture,
            $"session_key>={all.Min(session => session.SessionKey)}&session_key<={all.Max(session => session.SessionKey)}");
        var client = http.CreateClient(ApiNames.OpenF1);
        var weather = client.GetJsonAsync<List<OpenF1WeatherRow>>($"weather?{keys}", ApiNames.OpenF1, ct);
        var safetyCars = client.GetJsonAsync<List<OpenF1RaceControlRow>>($"race_control?{keys}&category=SafetyCar", ApiNames.OpenF1, ct);
        var redFlags = client.GetJsonAsync<List<OpenF1RaceControlRow>>($"race_control?{keys}&flag=RED", ApiNames.OpenF1, ct);
        var chequeredFlags = client.GetJsonAsync<List<OpenF1RaceControlRow>>($"race_control?{keys}&flag=CHEQUERED", ApiNames.OpenF1, ct);
        await Task.WhenAll(weather, safetyCars, redFlags, chequeredFlags);

        var readings = (await weather).ToLookup(reading => reading.SessionKey);
        var messages = (await safetyCars).Concat(await redFlags).ToLookup(message => message.SessionKey);
        var chequered = (await chequeredFlags).ToLookup(message => message.SessionKey);
        return new SeasonTrackData(season, [.. races.Select(race => new TrackSession(
            race.SessionKey,
            race.DateStart,
            race.DateEnd,
            chequered[race.SessionKey].Min(message => (DateTimeOffset?)message.Date),
            [.. readings[race.SessionKey].Select(reading => new RainReading(reading.Date, reading.Rainfall > 0))],
            // A message without text keeps its flag, so a red flag still counts.
            [.. messages[race.SessionKey].Select(message =>
                new RaceControlMessage(message.Date, message.LapNumber, message.Category, message.Flag, message.Message ?? ""))]))]);
    }
}
