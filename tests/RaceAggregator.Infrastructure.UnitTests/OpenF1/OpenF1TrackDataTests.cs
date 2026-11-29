using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Track;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.OpenF1;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.OpenF1;

public class OpenF1TrackDataTests
{
    private const string KeyRange = "session_key%3E=9626&session_key%3C=9644";

    // The sessions of São Paulo (meeting 1249) and Las Vegas (1250); the weather and race-control samples hold São Paulo's race only.
    private static ScriptedHandler Season2024(object? sessions = null, object? redFlags = null) => new ScriptedHandler()
        .Route("v1/sessions?year=2024", sessions ?? (HttpStatusCode.OK, "openf1/sessions-2024.json"))
        .Route($"v1/weather?{KeyRange}", (HttpStatusCode.OK, "openf1/weather-9636.json"))
        .Route($"v1/race_control?{KeyRange}&category=SafetyCar", (HttpStatusCode.OK, "openf1/race-control-sc.json"))
        .Route($"v1/race_control?{KeyRange}&flag=RED", redFlags ?? (HttpStatusCode.OK, "openf1/race-control-red.json"))
        .Route($"v1/race_control?{KeyRange}&flag=CHEQUERED", (HttpStatusCode.OK, "openf1/race-control-chequered.json"));

    private static Func<HttpResponseMessage> Json(string body) =>
        () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static IHttpClientFactory Clients(ScriptedHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ApiNames.OpenF1).Returns(_ => new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://api.openf1.org/v1/"),
        });
        return factory;
    }

    private static OpenF1Sessions Sessions(IHttpClientFactory clients) => new(
        clients,
        new ServiceCollection().AddHybridCache().Services.BuildServiceProvider().GetRequiredService<HybridCache>(),
        new CacheOptions());

    private static OpenF1TrackData Create(ScriptedHandler handler)
    {
        var clients = Clients(handler);
        return new OpenF1TrackData(clients, Sessions(clients));
    }

    [Fact]
    public async Task Range_spans_the_lowest_to_highest_session_key()
    {
        var handler = Season2024();

        await Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        handler.Requests.Select(r => r.RequestUri!.PathAndQuery).ShouldBe(
        [
            "/v1/sessions?year=2024",
            "/v1/weather?session_key%3E=9626&session_key%3C=9644",
            "/v1/race_control?session_key%3E=9626&session_key%3C=9644&category=SafetyCar",
            "/v1/race_control?session_key%3E=9626&session_key%3C=9644&flag=RED",
            "/v1/race_control?session_key%3E=9626&session_key%3C=9644&flag=CHEQUERED",
        ], ignoreOrder: true);
    }

    [Fact]
    public async Task Keeps_race_sessions_with_readings_messages_and_chequered_flag()
    {
        var data = await Create(Season2024()).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        data.Year.ShouldBe(2024);
        data.RaceSessions.Select(s => s.SessionKey).ShouldBe([9636, 9644]);
        var saoPaulo = data.RaceSessions[0];
        saoPaulo.SlotStart.ShouldBe(DateTimeOffset.Parse("2024-11-03T15:30:00Z"));
        saoPaulo.SlotEnd.ShouldBe(DateTimeOffset.Parse("2024-11-03T17:30:00Z"));
        saoPaulo.ChequeredAt.ShouldBe(DateTimeOffset.Parse("2024-11-03T17:56:52Z"));
        saoPaulo.Readings.Length.ShouldBe(201);
        saoPaulo.Readings.Count(r => r.Rainfall).ShouldBe(117);
        saoPaulo.Readings[0].ShouldBe(new RainReading(DateTimeOffset.Parse("2024-11-03T14:38:25.648Z"), true));
        saoPaulo.Messages.Select(m => m.Message).ShouldBe(
        [
            "VIRTUAL SAFETY CAR DEPLOYED", "VIRTUAL SAFETY CAR ENDING", "SAFETY CAR DEPLOYED",
            "SAFETY CAR DEPLOYED", "SAFETY CAR IN THIS LAP", "RED FLAG",
        ], ignoreOrder: true);
        saoPaulo.Messages.Single(m => m.Flag == "RED")
            .ShouldBe(new RaceControlMessage(DateTimeOffset.Parse("2024-11-03T16:37:22Z"), 32, "Flag", "RED", "RED FLAG"));

        var lasVegas = data.RaceSessions[1];
        lasVegas.ChequeredAt.ShouldBeNull();
        lasVegas.Readings.IsDefault.ShouldBeFalse();
        lasVegas.Readings.ShouldBeEmpty();
        lasVegas.Messages.IsDefault.ShouldBeFalse();
        lasVegas.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancelled_race_sessions_are_dropped()
    {
        var sessions = JsonNode.Parse(SampleFiles.Read("openf1/sessions-2024.json"))!.AsArray();
        sessions.Single(s => (int)s!["session_key"]! == 9644)!["is_cancelled"] = true;

        var data = await Create(Season2024(sessions: Json(sessions.ToJsonString())))
            .GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        data.RaceSessions.Select(s => s.SessionKey).ShouldBe([9636]);
    }

    [Fact]
    public async Task Race_control_message_without_text_keeps_its_flag()
    {
        var redFlag = Json("""[{"session_key":9636,"date":"2024-11-03T16:37:22+00:00","lap_number":32,"category":"Flag","flag":"RED","message":null}]""");

        var data = await Create(Season2024(redFlags: redFlag)).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        data.RaceSessions[0].Messages.Single(m => m.Flag == "RED").Message.ShouldBe("");
    }

    [Fact]
    public async Task Sessions_are_fetched_once_per_season()
    {
        var handler = Season2024();
        var clients = Clients(handler);
        var sessions = Sessions(clients);

        await new OpenF1TrackData(clients, sessions).GetSeasonAsync(2024, TestContext.Current.CancellationToken);
        await new OpenF1TrackData(clients, sessions).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        handler.Requests.Count(r => r.RequestUri!.AbsolutePath == "/v1/sessions").ShouldBe(1);
    }

    [Theory]
    [InlineData("no sessions")]
    [InlineData("no race sessions")]
    public async Task Season_without_a_race_session_is_a_provider_error(string answer)
    {
        // An empty list is how OpenF1's "No results found." reaches the adapter.
        var sessions = JsonNode.Parse(SampleFiles.Read("openf1/sessions-2024.json"))!.AsArray();
        sessions.RemoveAll(s => answer == "no sessions" || (string)s!["session_name"]! == "Race");

        var exception = await Should.ThrowAsync<SourceUnavailableException>(() =>
            Create(Season2024(sessions: Json(sessions.ToJsonString()))).GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        exception.Provider.ShouldBe(ApiNames.OpenF1);
        exception.Failure.ShouldBe(SourceFailure.ProviderError);
        exception.Detail.ShouldBe("empty season");
    }

    [Fact]
    public async Task An_empty_sessions_answer_is_not_cached()
    {
        var answers = new Queue<string>(["[]", SampleFiles.Read("openf1/sessions-2024.json")]);
        var handler = Season2024(sessions: (Func<HttpResponseMessage>)(() =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answers.Dequeue()) }));
        var clients = Clients(handler);
        var sessions = Sessions(clients);

        await Should.ThrowAsync<SourceUnavailableException>(() =>
            new OpenF1TrackData(clients, sessions).GetSeasonAsync(2024, TestContext.Current.CancellationToken));
        var data = await new OpenF1TrackData(clients, sessions).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        data.RaceSessions.Select(s => s.SessionKey).ShouldBe([9636, 9644]);
        handler.Requests.Count(r => r.RequestUri!.AbsolutePath == "/v1/sessions").ShouldBe(2);
    }
}
