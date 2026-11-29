using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.Caching.Hybrid;
using RaceAggregator.Application.Sources;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenF1;

[ImmutableObject(true)]
public sealed record OpenF1Session(
    int SessionKey,
    int MeetingKey,
    string SessionName,
    DateTimeOffset DateStart,
    DateTimeOffset DateEnd,
    bool IsCancelled,
    string Location,
    string CountryName,
    string CircuitShortName);

/// <summary>A season's sessions, cached under their own key so every OpenF1 adapter that needs them shares one call.</summary>
public sealed class OpenF1Sessions(IHttpClientFactory http, HybridCache cache, CacheOptions options)
{
    private readonly HybridCacheEntryOptions _entry = options.CreateDefaultEntry();

    public async Task<ImmutableArray<OpenF1Session>> GetAsync(int season, CancellationToken ct)
    {
        var cached = await cache.GetOrCreateAsync(
            CacheKeys.Sessions(season),
            async token => new CachedItems<OpenF1Session>(await FetchAsync(season, token)),
            _entry,
            cancellationToken: ct);
        return cached.Items;
    }

    internal static bool IsRace(OpenF1Session session) => session.SessionName == "Race" && !session.IsCancelled;

    // Only completed seasons are requested, so a season without a held race is a fault upstream; failing keeps it out of the cache.
    internal static SourceUnavailableException EmptySeason() => new(ApiNames.OpenF1, SourceFailure.ProviderError, "empty season");

    private async Task<ImmutableArray<OpenF1Session>> FetchAsync(int season, CancellationToken ct)
    {
        var rows = await http.CreateClient(ApiNames.OpenF1).GetJsonAsync<List<OpenF1SessionRow>>(
            string.Create(CultureInfo.InvariantCulture, $"sessions?year={season}"), ApiNames.OpenF1, ct);
        ImmutableArray<OpenF1Session> sessions = [.. rows.Select(row => new OpenF1Session(
            row.SessionKey,
            row.MeetingKey,
            row.SessionName ?? "",
            row.DateStart,
            row.DateEnd,
            row.IsCancelled,
            row.Location ?? "",
            row.CountryName ?? "",
            row.CircuitShortName ?? ""))];
        return sessions.Any(IsRace) ? sessions : throw EmptySeason();
    }
}
