using System.Globalization;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.Jolpica;

public sealed class JolpicaRaceResults(IHttpClientFactory http, IOptions<JolpicaOptions> options) : IRaceResultsSource
{
    public async Task<Season> GetSeasonAsync(int season, CancellationToken ct)
    {
        var client = http.CreateClient(ApiNames.Jolpica);
        var pageSize = options.Value.PageSize;

        var first = await FetchPageAsync(client, season, 0, ct);
        if (!int.TryParse(first.Total, NumberStyles.None, CultureInfo.InvariantCulture, out var total))
        {
            throw new SourceUnavailableException(ApiNames.Jolpica, SourceFailure.ProviderError, "missing total");
        }

        var rest = await Task.WhenAll(
            Enumerable.Range(1, Math.Max(0, (total - 1) / pageSize))
                .Select(page => FetchPageAsync(client, season, page * pageSize, ct)));

        // A round's results can straddle two pages; pages arrive in offset order, so appending keeps finishing order.
        var rounds = new SortedDictionary<int, (JolpicaRace Race, List<JolpicaResult> Results)>();
        foreach (var race in new[] { first }.Concat(rest).SelectMany(page => page.RaceTable?.Races ?? []))
        {
            if (!int.TryParse(race.Round, NumberStyles.None, CultureInfo.InvariantCulture, out var round))
            {
                throw new SourceUnavailableException(ApiNames.Jolpica, SourceFailure.ProviderError, "missing round");
            }

            if (!rounds.TryGetValue(round, out var entry))
            {
                entry = (race, []);
                rounds[round] = entry;
            }

            entry.Results.AddRange(race.Results ?? []);
        }

        // Only completed seasons are requested, so a season without races is a fault upstream; failing keeps it out of the cache.
        if (rounds.Count == 0)
        {
            throw new SourceUnavailableException(ApiNames.Jolpica, SourceFailure.ProviderError, "empty season");
        }

        return new Season(
            season,
            [.. rounds.Select(r => JolpicaMapper.MapRace(season, r.Key, r.Value.Race, r.Value.Results))]);
    }

    private async Task<JolpicaData> FetchPageAsync(HttpClient client, int season, int offset, CancellationToken ct)
    {
        var url = string.Create(CultureInfo.InvariantCulture,
            $"{season}/results.json?limit={options.Value.PageSize}&offset={offset}");
        var response = await client.GetJsonAsync<JolpicaResponse>(url, ApiNames.Jolpica, ct);
        return response.MrData
            ?? throw new SourceUnavailableException(ApiNames.Jolpica, SourceFailure.ProviderError, "missing MRData");
    }
}
