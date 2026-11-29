using System.Collections.Immutable;
using System.Diagnostics;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Application.UnitTests.Seasons;

public class WeatherEnricherTests
{
    private static readonly WeatherSettings Settings = new(8, TimeSpan.FromSeconds(30));
    private static readonly GeoPoint SaoPauloPoint = new(-23.7036, -46.6997);
    private static readonly GeoPoint LasVegasPoint = new(36.1147, -115.173);

    private readonly IWeatherSource _weather = Substitute.For<IWeatherSource>();

    private static DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc);

    private static HourlyReading Reading(string utc) => new(At(utc), 20, 0.4, 10, 20, 61);

    private static Race Race(int round, DateTimeOffset scheduledStart, GeoPoint? location) => new(
        2024,
        round,
        $"Round {round} Grand Prix",
        scheduledStart,
        null,
        new Circuit("Circuit", "Town", "Country", location),
        $"2024 Round {round} Grand Prix",
        []);

    private static Race SaoPaulo() => Race(21, At("2024-11-03T17:00:00Z"), SaoPauloPoint);

    private static Race LasVegas() => Race(22, At("2024-11-23T06:00:00Z"), LasVegasPoint);

    private static EnrichmentContext Context(int? onlyRound, params Race[] races) => new(
        2024,
        onlyRound,
        Task.FromResult(new Sourced<Season>(new Season(2024, [.. races]), "jolpica", DataOrigin.Primary, null)),
        TestContext.Current.CancellationToken);

    private WeatherEnricher Enricher(WeatherSettings? settings = null) => new(_weather, settings ?? Settings);

    private static ImmutableArray<HourlyReading> Applied(Enrichment enrichment, Race race)
    {
        var builder = new RaceRecordBuilder(race);
        if (enrichment.Contributions.TryGetValue(race.Round, out var contribute))
        {
            contribute(builder);
        }

        return builder.Hourly;
    }

    private void Returns(GeoPoint location, params HourlyReading[] readings) => _weather
        .GetHourlyAsync(location, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
        .Returns([.. readings]);

    private void Fails(GeoPoint location, SourceFailure failure = SourceFailure.ProviderError) => _weather
        .GetHourlyAsync(location, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
        .Returns(Task.FromException<ImmutableArray<HourlyReading>>(new SourceUnavailableException("open-meteo", failure)));

    private static async Task<ImmutableArray<HourlyReading>> UntilCancelled(CancellationToken cancellation)
    {
        await Task.Delay(Timeout.Infinite, cancellation);
        throw new UnreachableException();
    }

    [Fact]
    public async Task Gives_each_race_its_hourly_readings()
    {
        Returns(SaoPauloPoint, Reading("2024-11-03T17:00:00Z"));
        Returns(LasVegasPoint, Reading("2024-11-23T06:00:00Z"), Reading("2024-11-23T07:00:00Z"));
        var saoPaulo = SaoPaulo();
        var lasVegas = LasVegas();

        var enrichment = await Enricher().EnrichAsync(Context(null, saoPaulo, lasVegas), TestContext.Current.CancellationToken);

        Applied(enrichment, saoPaulo).ShouldBe([Reading("2024-11-03T17:00:00Z")]);
        Applied(enrichment, lasVegas).Length.ShouldBe(2);
        enrichment.Status.ShouldBe(new SectionStatus("weather", "open-meteo", null, SectionState.Ok, null));
    }

    [Fact]
    public async Task Fetches_three_days_around_the_scheduled_date()
    {
        Returns(LasVegasPoint);
        Returns(SaoPauloPoint);
        // 23:30 at UTC-3 is already the next day in UTC.
        var lateEvening = Race(21, DateTimeOffset.Parse("2024-11-03T23:30:00-03:00"), SaoPauloPoint);

        await Enricher().EnrichAsync(Context(null, LasVegas(), lateEvening), TestContext.Current.CancellationToken);

        _ = _weather.Received(1).GetHourlyAsync(LasVegasPoint, new DateOnly(2024, 11, 22), new DateOnly(2024, 11, 24), Arg.Any<CancellationToken>());
        _ = _weather.Received(1).GetHourlyAsync(SaoPauloPoint, new DateOnly(2024, 11, 3), new DateOnly(2024, 11, 5), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task No_coordinates_anywhere_is_unavailable_with_its_detail()
    {
        var enrichment = await Enricher().EnrichAsync(
            Context(null, Race(21, At("2024-11-03T17:00:00Z"), null), Race(22, At("2024-11-23T06:00:00Z"), null)),
            TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(
            new SectionStatus("weather", "open-meteo", null, SectionState.Unavailable, "no circuit coordinates"));
        enrichment.Contributions.ShouldBeEmpty();
        _ = _weather.DidNotReceiveWithAnyArgs().GetHourlyAsync(default!, default, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Races_without_coordinates_make_no_call()
    {
        Returns(SaoPauloPoint, Reading("2024-11-03T17:00:00Z"));

        var enrichment = await Enricher().EnrichAsync(
            Context(null, SaoPaulo(), Race(22, At("2024-11-23T06:00:00Z"), null)), TestContext.Current.CancellationToken);

        enrichment.Contributions.Keys.ShouldBe([21]);
        enrichment.Status.Status.ShouldBe(SectionState.Ok);
        _ = _weather.Received(1).GetHourlyAsync(Arg.Any<GeoPoint>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task One_race_failure_does_not_stop_the_others()
    {
        Returns(SaoPauloPoint, Reading("2024-11-03T17:00:00Z"));
        Fails(LasVegasPoint);

        var enrichment = await Enricher().EnrichAsync(Context(null, SaoPaulo(), LasVegas()), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(new SectionStatus(
            "weather", "open-meteo", null, SectionState.Partial, "weather fetch failed for 1 of 2 races"));
        enrichment.Contributions.Keys.ShouldBe([21]);
    }

    [Fact]
    public async Task Every_race_failing_is_unavailable()
    {
        Fails(SaoPauloPoint);
        Fails(LasVegasPoint);

        var enrichment = await Enricher().EnrichAsync(Context(null, SaoPaulo(), LasVegas()), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(new SectionStatus(
            "weather", "open-meteo", null, SectionState.Unavailable, "provider error"));
        enrichment.Contributions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_race_failing_the_same_way_reports_that_failure()
    {
        Fails(SaoPauloPoint, SourceFailure.CircuitOpen);
        Fails(LasVegasPoint, SourceFailure.CircuitOpen);

        var enrichment = await Enricher().EnrichAsync(Context(null, SaoPaulo(), LasVegas()), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(new SectionStatus("weather", "open-meteo", null, SectionState.Unavailable, "circuit open"));
    }

    [Fact]
    public async Task Every_race_failing_differently_is_a_provider_error()
    {
        Fails(SaoPauloPoint, SourceFailure.CircuitOpen);
        Fails(LasVegasPoint, SourceFailure.RateLimited);

        var enrichment = await Enricher().EnrichAsync(Context(null, SaoPaulo(), LasVegas()), TestContext.Current.CancellationToken);

        enrichment.Status.ShouldBe(new SectionStatus("weather", "open-meteo", null, SectionState.Unavailable, "provider error"));
    }

    [Fact]
    public async Task Expired_limit_keeps_finished_races()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Returns(SaoPauloPoint, Reading("2024-11-03T17:00:00Z"));
        // With one slot, Las Vegas starts only after São Paulo has finished; its call then runs the limit out.
        _weather.GetHourlyAsync(LasVegasPoint, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                limit.Cancel();
                return UntilCancelled(call.ArgAt<CancellationToken>(3));
            });

        var enrichment = await Enricher(new WeatherSettings(1, TimeSpan.FromSeconds(30)))
            .EnrichAsync(Context(null, SaoPaulo(), LasVegas()), limit.Token);

        enrichment.Status.ShouldBe(new SectionStatus("weather", "open-meteo", null, SectionState.Partial, "timeout"));
        enrichment.Contributions.Keys.ShouldBe([21]);
    }

    [Fact]
    public async Task Expired_limit_with_nothing_finished_is_unavailable()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _weather.GetHourlyAsync(Arg.Any<GeoPoint>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => UntilCancelled(call.ArgAt<CancellationToken>(3)));

        var enriching = Enricher().EnrichAsync(Context(null, SaoPaulo(), LasVegas()), limit.Token);
        await limit.CancelAsync();

        var enrichment = await enriching;
        enrichment.Status.ShouldBe(new SectionStatus("weather", "open-meteo", null, SectionState.Unavailable, "timeout"));
        enrichment.Contributions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Client_abort_is_not_caught()
    {
        using var client = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _weather.GetHourlyAsync(Arg.Any<GeoPoint>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => UntilCancelled(call.ArgAt<CancellationToken>(3)));
        var context = Context(null, SaoPaulo()) with { RequestAborted = client.Token };

        // The loader links the request's token into the enricher's.
        var enriching = Enricher().EnrichAsync(context, client.Token);
        await client.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => enriching);
    }

    [Fact]
    public async Task Only_round_fetches_one_race()
    {
        Returns(LasVegasPoint, Reading("2024-11-23T06:00:00Z"));

        var enrichment = await Enricher().EnrichAsync(Context(22, SaoPaulo(), LasVegas()), TestContext.Current.CancellationToken);

        enrichment.Contributions.Keys.ShouldBe([22]);
        enrichment.Status.Status.ShouldBe(SectionState.Ok);
        _ = _weather.Received(1).GetHourlyAsync(Arg.Any<GeoPoint>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
        _ = _weather.Received(1).GetHourlyAsync(LasVegasPoint, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Calls_in_flight_never_exceed_the_limit()
    {
        var inFlight = 0;
        var peak = 0;
        _weather.GetHourlyAsync(Arg.Any<GeoPoint>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                var now = Interlocked.Increment(ref inFlight);
                InterlockedMax(ref peak, now);
                await Task.Delay(20, TestContext.Current.CancellationToken);
                Interlocked.Decrement(ref inFlight);
                return ImmutableArray<HourlyReading>.Empty;
            });
        var races = Enumerable.Range(1, 6)
            .Select(round => Race(round, At("2024-03-02T15:00:00Z").AddDays(round * 7), new GeoPoint(round, round)))
            .ToArray();

        var enrichment = await Enricher(new WeatherSettings(2, TimeSpan.FromSeconds(30)))
            .EnrichAsync(Context(null, races), TestContext.Current.CancellationToken);

        peak.ShouldBe(2);
        enrichment.Contributions.Count.ShouldBe(6);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }
}
