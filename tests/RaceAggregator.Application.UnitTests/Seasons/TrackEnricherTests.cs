using System.Diagnostics;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Track;

namespace RaceAggregator.Application.UnitTests.Seasons;

public class TrackEnricherTests
{
    private static readonly TrackSettings Settings = new(2023, TimeSpan.FromSeconds(30), TimeSpan.FromHours(48));

    private readonly ITrackDataSource _track = Substitute.For<ITrackDataSource>();

    private static DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc);

    private static Race Race(int round, DateTimeOffset scheduledStart) => new(
        2024,
        round,
        $"Round {round} Grand Prix",
        scheduledStart,
        null,
        new Circuit("Circuit", "Town", "Country", null),
        $"2024 Round {round} Grand Prix",
        []);

    private static TrackSession Session(int key, DateTimeOffset slotStart) => new(key, slotStart, slotStart.AddHours(2), null, [], []);

    private static EnrichmentContext Context(int season, int? onlyRound, params Race[] races) => new(
        season,
        onlyRound,
        Task.FromResult(new Sourced<Season>(new Season(season, [.. races]), "jolpica", DataOrigin.Primary, null)),
        TestContext.Current.CancellationToken);

    private TrackEnricher Enricher(params TrackSession[] sessions)
    {
        _track.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(new SeasonTrackData(2024, [.. sessions]));
        return new TrackEnricher(_track, Settings);
    }

    private static TrackSession? Applied(Enrichment enrichment, Race race)
    {
        var builder = new RaceRecordBuilder(race);
        if (enrichment.Contributions.TryGetValue(race.Round, out var contribute))
        {
            contribute(builder);
        }

        return builder.Track;
    }

    private static async Task<SeasonTrackData> UntilCancelled(CancellationToken cancellation)
    {
        await Task.Delay(Timeout.Infinite, cancellation);
        throw new UnreachableException();
    }

    [Fact]
    public async Task Matches_the_closest_session_within_48_hours()
    {
        var saoPaulo = Race(21, At("2024-11-03T17:00:00Z"));
        var lasVegas = Race(22, At("2024-11-23T06:00:00Z"));
        var startedEarly = Session(9636, At("2024-11-03T15:30:00Z"));     // 90 minutes before the scheduled start
        var dayLater = Session(9644, At("2024-11-24T06:00:00Z"));         // the scheduled date is a day off
        var fartherFromSaoPaulo = Session(1, At("2024-11-04T17:00:00Z"));
        var fartherFromLasVegas = Session(2, At("2024-11-21T14:00:00Z"));

        var enrichment = await Enricher(fartherFromSaoPaulo, startedEarly, fartherFromLasVegas, dayLater)
            .EnrichAsync(Context(2024, null, saoPaulo, lasVegas), TestContext.Current.CancellationToken);

        Applied(enrichment, saoPaulo).ShouldBeSameAs(startedEarly);
        Applied(enrichment, lasVegas).ShouldBeSameAs(dayLater);
        enrichment.Status.ShouldBe(new SectionStatus("track", "openf1", null, SectionState.Ok, null));
    }

    [Fact]
    public async Task Seasons_before_2023_are_not_covered_and_make_no_call()
    {
        var enricher = new TrackEnricher(_track, Settings);

        var enrichment = await enricher.EnrichAsync(
            Context(2022, null, Race(1, At("2022-03-20T15:00:00Z"))), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(
            new SectionStatus("track", "openf1", null, SectionState.NotCovered, "OpenF1 has no data before 2023"));
        enrichment.Contributions.ShouldBeEmpty();
        _ = _track.DidNotReceiveWithAnyArgs().GetSeasonAsync(default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Lockout_makes_the_section_unavailable()
    {
        _track.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(
            Task.FromException<SeasonTrackData>(new SourceUnavailableException("openf1", SourceFailure.LiveSessionLockout)));
        var enricher = new TrackEnricher(_track, Settings);

        var enrichment = await enricher.EnrichAsync(
            Context(2024, null, Race(21, At("2024-11-03T17:00:00Z"))), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(
            new SectionStatus("track", "openf1", null, SectionState.Unavailable, "live session lockout"));
        enrichment.Contributions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unmatched_races_are_ok_with_a_count()
    {
        var matched = Race(1, At("2024-03-02T15:00:00Z"));
        var enricher = Enricher(Session(9472, At("2024-03-02T15:00:00Z")));

        var enrichment = await enricher.EnrichAsync(
            Context(2024, null, matched, Race(2, At("2024-03-09T17:00:00Z")), Race(3, At("2024-03-24T04:00:00Z"))),
            TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(
            new SectionStatus("track", "openf1", null, SectionState.Ok, "no track data for 2 races"));
        enrichment.Contributions.Keys.ShouldBe([1]);
    }

    [Fact]
    public async Task Only_round_contributes_once()
    {
        var enricher = Enricher(
            Session(9472, At("2024-03-02T15:00:00Z")),
            Session(9480, At("2024-03-09T17:00:00Z")),
            Session(9488, At("2024-03-24T04:00:00Z")));

        var enrichment = await enricher.EnrichAsync(
            Context(2024, 2, Race(1, At("2024-03-02T15:00:00Z")), Race(2, At("2024-03-09T17:00:00Z")), Race(3, At("2024-03-24T04:00:00Z"))),
            TestContext.Current.CancellationToken);

        enrichment.Contributions.Keys.ShouldBe([2]);
        enrichment.Status.ShouldBe(new SectionStatus("track", "openf1", null, SectionState.Ok, null));
    }

    [Fact]
    public async Task Track_data_is_requested_before_the_races_arrive()
    {
        var races = new TaskCompletionSource<Sourced<Season>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var race = Race(21, At("2024-11-03T17:00:00Z"));
        var enricher = Enricher(Session(9636, At("2024-11-03T15:30:00Z")));

        var enriching = enricher.EnrichAsync(
            new EnrichmentContext(2024, null, races.Task, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        _ = _track.Received(1).GetSeasonAsync(2024, Arg.Any<CancellationToken>());
        enriching.IsCompleted.ShouldBeFalse();
        races.SetResult(new Sourced<Season>(new Season(2024, [race]), "jolpica", DataOrigin.Primary, null));
        (await enriching).Contributions.Keys.ShouldBe([21]);
    }

    [Fact]
    public async Task Expired_time_limit_makes_the_section_a_timeout()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _track.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(call => UntilCancelled(call.ArgAt<CancellationToken>(1)));
        var enricher = new TrackEnricher(_track, Settings);

        var enriching = enricher.EnrichAsync(Context(2024, null, Race(21, At("2024-11-03T17:00:00Z"))), limit.Token);
        await limit.CancelAsync();

        (await enriching).Status.ShouldBe(new SectionStatus("track", "openf1", null, SectionState.Unavailable, "timeout"));
    }

    [Fact]
    public async Task Client_abort_is_not_caught()
    {
        using var client = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _track.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(call => UntilCancelled(call.ArgAt<CancellationToken>(1)));
        var enricher = new TrackEnricher(_track, Settings);
        var context = Context(2024, null, Race(21, At("2024-11-03T17:00:00Z"))) with { RequestAborted = client.Token };

        // The loader links the request's token into the enricher's.
        var enriching = enricher.EnrichAsync(context, client.Token);
        await client.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => enriching);
    }
}
