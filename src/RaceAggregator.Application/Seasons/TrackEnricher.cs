using System.Collections.Immutable;
using System.Collections.ObjectModel;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Track;

namespace RaceAggregator.Application.Seasons;

public sealed record TrackSettings(int FirstSeason, TimeSpan TimeLimit, TimeSpan MatchTolerance);

/// <summary>Gives each race the track-side session OpenF1 recorded for it: rain readings, race control and the chequered flag.</summary>
public sealed class TrackEnricher(ITrackDataSource track, TrackSettings settings) : IRaceEnricher
{
    public string Section => "track";

    public string Provider => "openf1";

    public TimeSpan TimeLimit => settings.TimeLimit;

    public async Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation)
    {
        if (context.Season < settings.FirstSeason)
        {
            return Without(SectionState.NotCovered, $"OpenF1 has no data before {settings.FirstSeason}");
        }

        // Requested before the races are awaited: the season's sessions don't depend on them.
        SeasonTrackData data;
        try
        {
            data = await track.GetSeasonAsync(context.Season, cancellation);
        }
        catch (SourceUnavailableException ex)
        {
            return Without(SectionState.Unavailable, SourceFailureText.Describe(ex.Failure));
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            return Without(SectionState.Unavailable, SourceFailureText.Describe(SourceFailure.Timeout));
        }

        var races = (await context.Races).Value.Races
            .Where(race => context.OnlyRound is null || race.Round == context.OnlyRound);
        var contributions = new Dictionary<int, Action<RaceRecordBuilder>>();
        var unmatched = 0;
        foreach (var race in races)
        {
            if (Closest(data.RaceSessions, race.ScheduledStart) is { } session)
            {
                contributions[race.Round] = builder => builder.Track = session;
            }
            else
            {
                unmatched++;
            }
        }

        var detail = unmatched == 0 ? null : $"no track data for {unmatched} race{(unmatched == 1 ? "" : "s")}";
        return new Enrichment(new SectionStatus(Section, Provider, null, SectionState.Ok, detail), contributions);
    }

    private TrackSession? Closest(ImmutableArray<TrackSession> sessions, DateTimeOffset scheduledStart) => sessions
        .Where(session => (session.SlotStart - scheduledStart).Duration() <= settings.MatchTolerance)
        .MinBy(session => (session.SlotStart - scheduledStart).Duration());

    private Enrichment Without(SectionState state, string detail) => new(
        new SectionStatus(Section, Provider, null, state, detail),
        ReadOnlyDictionary<int, Action<RaceRecordBuilder>>.Empty);
}
