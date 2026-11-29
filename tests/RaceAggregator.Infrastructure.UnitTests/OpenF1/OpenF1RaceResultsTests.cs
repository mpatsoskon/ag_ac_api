using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.OpenF1;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.OpenF1;

public class OpenF1RaceResultsTests
{
    // São Paulo (meeting 1249) and Las Vegas (1250). The results hold Norris's Qualifying row, the São Paulo race rows of
    // Verstappen, Ocon and the disqualified Hülkenberg, and Ocon lapped in Las Vegas; the drivers cover those race rows.
    private static ScriptedHandler Season2024(
        object? sessions = null, object? meetings = null, object? results = null, object? grids = null, object? drivers = null) =>
        new ScriptedHandler()
            .Route("sessions?year=2024", sessions ?? (HttpStatusCode.OK, "openf1/sessions-2024.json"))
            .Route("meetings?year=2024", meetings ?? (HttpStatusCode.OK, "openf1/meetings-2024.json"))
            .Route("session_result?", results ?? (HttpStatusCode.OK, "openf1/session-result-9636.json"))
            .Route("starting_grid?", grids ?? (HttpStatusCode.OK, "openf1/starting-grid-1249.json"))
            .Route("drivers?", drivers ?? (HttpStatusCode.OK, "openf1/drivers-9636.json"));

    // Miami (meeting 1208) and Imola (1209), which was called off; the result and driver rows are Miami's winner.
    private static ScriptedHandler Imola2023() => new ScriptedHandler()
        .Route("sessions?year=2023", (HttpStatusCode.OK, "openf1/sessions-2023-imola.json"))
        .Route("meetings?year=2023", (HttpStatusCode.OK, "openf1/meetings-2023-imola.json"))
        .Route("session_result?", Json("""
            [{"position":1,"driver_number":1,"number_of_laps":57,"dnf":false,"dns":false,"dsq":false,"duration":5258.241,"gap_to_leader":0,"meeting_key":1208,"session_key":9078}]
            """))
        .Route("starting_grid?", Json("[]"))
        .Route("drivers?", Json("""
            [{"meeting_key":1208,"session_key":9078,"driver_number":1,"name_acronym":"VER","team_name":"Red Bull Racing","first_name":"Max","last_name":"Verstappen"}]
            """));

    private static Func<HttpResponseMessage> Json(string body) =>
        () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static JsonArray Rows(string sample) => JsonNode.Parse(SampleFiles.Read(sample))!.AsArray();

    private static string Reversed(string sample) =>
        new JsonArray([.. Rows(sample).Reverse().Select(row => row!.DeepClone())]).ToJsonString();

    private static JsonNode Row(JsonArray rows, string key, int value) => rows.Single(row => (int)row![key]! == value)!;

    private static JsonNode ResultRow(JsonArray results, int sessionKey, int driverNumber) =>
        results.Single(row => (int)row!["session_key"]! == sessionKey && (int)row["driver_number"]! == driverNumber)!;

    private static IHttpClientFactory Clients(ScriptedHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ApiNames.OpenF1).Returns(_ => new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://api.openf1.org/v1/"),
        });
        return factory;
    }

    private static OpenF1RaceResults Create(ScriptedHandler handler)
    {
        var clients = Clients(handler);
        var sessions = new OpenF1Sessions(
            clients,
            new ServiceCollection().AddHybridCache().Services.BuildServiceProvider().GetRequiredService<HybridCache>(),
            new CacheOptions());
        return new OpenF1RaceResults(clients, sessions);
    }

    [Fact]
    public async Task Maps_sao_paulo_2024_from_openf1()
    {
        using var _ = new CultureScope("de-DE");
        // Both lists arrive reversed, so the rounds can only come from the start times, and the grid only from the
        // Qualifying session: Verstappen started the Grand Prix 17th and the sprint 4th, from Sprint Qualifying.
        var handler = Season2024(
            sessions: Json(Reversed("openf1/sessions-2024.json")), grids: Json(Reversed("openf1/starting-grid-1249.json")));

        var season = await Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        season.Year.ShouldBe(2024);
        season.Races.Select(race => (race.Round, race.Name)).ShouldBe([(1, "São Paulo Grand Prix"), (2, "Las Vegas Grand Prix")]);
        var saoPaulo = season.Races[0];
        saoPaulo.ScheduledStart.ShouldBe(DateTimeOffset.Parse("2024-11-03T15:30:00Z"));
        saoPaulo.RaceTime.ShouldBe(TimeSpan.FromMilliseconds(7_614_430));
        saoPaulo.Circuit.ShouldBe(new Circuit("Interlagos", "São Paulo", "Brazil", null));
        saoPaulo.Circuit.Location.ShouldBeNull();
        saoPaulo.ArticleTitle.ShouldBe("2024 São Paulo Grand Prix");
        saoPaulo.Results.ShouldBe(
        [
            new RaceResult(new Driver("1", "VER", "Max Verstappen"), "Red Bull Racing", 1, "1", 17, Outcome.Finished, null, 69),
            new RaceResult(new Driver("31", "OCO", "Esteban Ocon"), "Alpine", 2, "2", 4, Outcome.Finished, null, 69),
            new RaceResult(new Driver("27", "HUL", "Nico Hulkenberg"), "Haas F1 Team", null, "D", 18, Outcome.Disqualified, null, 0),
        ]);
    }

    [Theory]
    [InlineData("7614.43", 7614.43)]
    [InlineData("\"+1 LAP\"", null)]
    [InlineData("[90.944, 84.844, 83.405]", null)]
    [InlineData("null", null)]
    public async Task Mixed_type_fields_do_not_break_parsing(string winnerDuration, double? raceSeconds)
    {
        // Around the winner's duration, the rows hold Qualifying's arrays, a lapped car's "+1 LAP" and nulls.
        var results = Rows("openf1/session-result-9636.json");
        ResultRow(results, 9636, 1)["duration"] = JsonNode.Parse(winnerDuration);

        var season = await Create(Season2024(results: Json(results.ToJsonString())))
            .GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        season.Races[0].RaceTime.ShouldBe(raceSeconds is null ? null : TimeSpan.FromSeconds(raceSeconds.Value));
        var lasVegas = season.Races[1];
        lasVegas.RaceTime.ShouldBeNull();
        lasVegas.Results.ShouldBe(
            [new RaceResult(new Driver("31", "OCO", "Esteban Ocon"), "Alpine", 17, "17", null, Outcome.Finished, null, 49)]);
    }

    [Fact]
    public async Task Cancelled_race_is_dropped_before_numbering()
    {
        var season = await Create(Imola2023()).GetSeasonAsync(2023, TestContext.Current.CancellationToken);

        season.Races.Select(race => (race.Round, race.Name)).ShouldBe([(1, "Miami Grand Prix")]);
    }

    [Theory]
    [InlineData("session")]
    [InlineData("meeting")]
    [InlineData("results")]
    public async Task Each_kind_of_cancellation_drops_the_race_before_numbering(string cancelled)
    {
        var sessions = Rows("openf1/sessions-2024.json");
        var meetings = Rows("openf1/meetings-2024.json");
        var results = Rows("openf1/session-result-9636.json");
        switch (cancelled)
        {
            case "session":
                Row(sessions, "session_key", 9636)["is_cancelled"] = true;
                break;
            case "meeting":
                Row(meetings, "meeting_key", 1249)["is_cancelled"] = true;
                break;
            default:
                results.RemoveAll(row => (int)row!["session_key"]! == 9636);
                break;
        }

        var season = await Create(Season2024(
                sessions: Json(sessions.ToJsonString()), meetings: Json(meetings.ToJsonString()), results: Json(results.ToJsonString())))
            .GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        season.Races.Select(race => (race.Round, race.Name)).ShouldBe([(1, "Las Vegas Grand Prix")]);
    }

    [Fact]
    public async Task Unflagged_null_position_is_disqualified()
    {
        // Austin 2023's disqualifications show in OpenF1 only as a missing position. Verstappen, first across the line,
        // is disqualified that way here, and Ocon is classified first.
        var results = Rows("openf1/session-result-9636.json");
        ResultRow(results, 9636, 1)["position"] = null;
        ResultRow(results, 9636, 31)["position"] = 1;

        var season = await Create(Season2024(results: Json(results.ToJsonString())))
            .GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        var saoPaulo = season.Races[0];
        var verstappen = saoPaulo.Results.Single(result => result.Driver.Code == "VER");
        verstappen.Outcome.ShouldBe(Outcome.Disqualified);
        verstappen.Position.ShouldBeNull();
        verstappen.PositionText.ShouldBe("D");
        RaceSummary.Of(saoPaulo).Winner!.Driver.Code.ShouldBe("OCO");
        saoPaulo.RaceTime.ShouldBe(TimeSpan.FromSeconds(7633.907));
    }

    [Fact]
    public async Task Disqualified_driver_keeps_no_position()
    {
        // OpenF1 clears a disqualified driver's position; one left on a flagged row must not make him the winner.
        var results = Rows("openf1/session-result-9636.json");
        ResultRow(results, 9636, 1)["dsq"] = true;
        ResultRow(results, 9636, 31)["position"] = 1;

        var season = await Create(Season2024(results: Json(results.ToJsonString())))
            .GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        var saoPaulo = season.Races[0];
        saoPaulo.Results.Single(result => result.Driver.Code == "VER").Position.ShouldBeNull();
        RaceSummary.Of(saoPaulo).Winner!.Driver.Code.ShouldBe("OCO");
        saoPaulo.RaceTime.ShouldBe(TimeSpan.FromSeconds(7633.907));
    }

    [Fact]
    public async Task Classified_retiree_keeps_its_position_as_text()
    {
        // OpenF1 flags a car classified after retiring, like five cars at Melbourne 2023, and keeps its position.
        var results = Rows("openf1/session-result-9636.json");
        ResultRow(results, 9644, 31)["dnf"] = true;

        var season = await Create(Season2024(results: Json(results.ToJsonString())))
            .GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        var ocon = season.Races[1].Results.ShouldHaveSingleItem();
        ocon.Outcome.ShouldBe(Outcome.Retired);
        ocon.Position.ShouldBe(17);
        ocon.PositionText.ShouldBe("17");
    }

    [Fact]
    public async Task Ranges_span_the_lowest_to_highest_keys()
    {
        var handler = Season2024();

        await Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        handler.Requests.Select(request => request.RequestUri!.PathAndQuery).ShouldBe(
        [
            "/v1/sessions?year=2024",
            "/v1/meetings?year=2024",
            "/v1/session_result?session_key%3E=9626&session_key%3C=9644",
            "/v1/starting_grid?meeting_key%3E=1249&meeting_key%3C=1250",
            "/v1/drivers?session_key%3E=9626&session_key%3C=9644",
        ], ignoreOrder: true);
    }

    [Theory]
    [InlineData("sessions")]
    [InlineData("race sessions")]
    [InlineData("results")]
    public async Task Season_without_a_held_race_is_a_provider_error(string empty)
    {
        // An empty results list is how OpenF1's "No results found." reaches the adapter.
        var sessions = Rows("openf1/sessions-2024.json");
        sessions.RemoveAll(row => (string)row!["session_name"]! == "Race");
        var handler = empty switch
        {
            "sessions" => Season2024(sessions: Json("[]")),
            "race sessions" => Season2024(sessions: Json(sessions.ToJsonString())),
            _ => Season2024(results: Json("[]")),
        };

        var exception = await Should.ThrowAsync<SourceUnavailableException>(() =>
            Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        exception.Provider.ShouldBe(ApiNames.OpenF1);
        exception.Failure.ShouldBe(SourceFailure.ProviderError);
        exception.Detail.ShouldBe("empty season");
    }

    [Theory]
    [InlineData("meetings")]
    [InlineData("drivers")]
    public async Task Missing_meeting_or_driver_is_a_provider_error(string missing)
    {
        var handler = missing == "meetings" ? Season2024(meetings: Json("[]")) : Season2024(drivers: Json("[]"));

        var exception = await Should.ThrowAsync<SourceUnavailableException>(() =>
            Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        exception.Provider.ShouldBe(ApiNames.OpenF1);
        exception.Failure.ShouldBe(SourceFailure.ProviderError);
    }
}
