using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using RaceAggregator.Api.IntegrationTests.TestDoubles;
using RaceAggregator.Infrastructure.Http;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

/// <summary>
/// The whole app with only the network faked: recorded responses from <c>Samples/e2e</c> for season 2024,
/// trimmed to rounds 21 and 22.
/// </summary>
public class EndToEndTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Season2024 = "/api/races?season=2024";

    /// <summary>The outbound calls one cold load of the season makes, measured on a fresh app.</summary>
    private async Task<int> ColdLoadCallsAsync()
    {
        var network = new SampleHandler("e2e");
        await using var app = factory.WithNetwork(network);
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync(Season2024, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return network.Calls;
    }

    [Fact]
    public async Task Repeat_request_makes_no_outbound_calls_and_leaves_statistics_unchanged()
    {
        var network = new SampleHandler("e2e");
        await using var app = factory.WithNetwork(network);
        var client = await app.CreateClientAs("demo");
        var admin = await app.CreateClientAs("admin");

        var cold = await client.GetAsync(Season2024, TestContext.Current.CancellationToken);
        var callsAfterCold = network.Calls;
        var jolpicaCallsAfterCold = network.CallsTo("api.jolpi.ca");
        var statisticsAfterCold = await admin.GetStringAsync("/api/statistics", TestContext.Current.CancellationToken);
        var repeat = await client.GetAsync(Season2024, TestContext.Current.CancellationToken);

        cold.StatusCode.ShouldBe(HttpStatusCode.OK);
        repeat.StatusCode.ShouldBe(HttpStatusCode.OK);
        callsAfterCold.ShouldBeGreaterThan(0);
        JolpicaRequests(statisticsAfterCold).ShouldBe(jolpicaCallsAfterCold);
        network.Calls.ShouldBe(callsAfterCold);
        (await admin.GetStringAsync("/api/statistics", TestContext.Current.CancellationToken))
            .ShouldBe(statisticsAfterCold);
        (await repeat.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .ShouldBe(await cold.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Track_data_from_openf1_reaches_both_races()
    {
        await using var app = factory.WithNetwork(new SampleHandler("e2e"));
        var client = await app.CreateClientAs("demo");

        var body = await client.GetFromJsonAsync<JsonElement>(Season2024, TestContext.Current.CancellationToken);

        body.GetProperty("sources").EnumerateArray()
            .Single(source => source.GetProperty("section").GetString() == "track").GetRawText()
            .ShouldBe("""{"section":"track","provider":"openf1","origin":null,"status":"ok","detail":null}""");
        var items = body.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("round").GetInt32()).ShouldBe([21, 22]);
        // São Paulo: rain in 97 of the 127 readings inside the race window, two safety cars, one virtual, one red flag.
        items[0].GetProperty("track").GetRawText()
            .ShouldBe("""{"rainShare":0.76,"safetyCars":2,"virtualSafetyCars":1,"redFlags":1}""");
        items[1].GetProperty("track").GetRawText()
            .ShouldBe("""{"rainShare":0,"safetyCars":0,"virtualSafetyCars":0,"redFlags":0}""");
    }

    [Fact]
    public async Task Weather_from_open_meteo_reaches_the_races()
    {
        await using var app = factory.WithNetwork(new SampleHandler("e2e"));
        var client = await app.CreateClientAs("demo");

        var body = await client.GetFromJsonAsync<JsonElement>(Season2024, TestContext.Current.CancellationToken);

        body.GetProperty("sources").EnumerateArray()
            .Single(source => source.GetProperty("section").GetString() == "weather").GetRawText()
            .ShouldBe("""{"section":"weather","provider":"open-meteo","origin":null,"status":"ok","detail":null}""");
        var saoPaulo = body.GetProperty("items").EnumerateArray().First().GetProperty("weather");
        saoPaulo.GetProperty("precipitationMm").GetDouble().ShouldBeGreaterThan(0);
        saoPaulo.GetProperty("temperatureC").GetDouble().ShouldBeGreaterThan(0);
        saoPaulo.GetProperty("maxWindKmh").GetDouble().ShouldBeGreaterThan(0);
        saoPaulo.GetProperty("maxGustKmh").GetDouble().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Articles_from_wikipedia_reach_the_races_and_the_season()
    {
        await using var app = factory.WithNetwork(new SampleHandler("e2e"));
        var client = await app.CreateClientAs("demo");

        var body = await client.GetFromJsonAsync<JsonElement>(Season2024, TestContext.Current.CancellationToken);

        body.GetProperty("sources").EnumerateArray()
            .Single(source => source.GetProperty("section").GetString() == "articles").GetRawText()
            .ShouldBe("""{"section":"articles","provider":"wikipedia","origin":null,"status":"ok","detail":null}""");
        var articles = body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("article")).ToList();
        articles.Select(article => article.GetProperty("title").GetString())
            .ShouldBe(["2024 São Paulo Grand Prix", "2024 Las Vegas Grand Prix"]);
        articles[0].GetProperty("url").GetString().ShouldBe("https://en.wikipedia.org/wiki/2024_S%C3%A3o_Paulo_Grand_Prix");
        var seasonArticle = body.GetProperty("seasonArticle");
        seasonArticle.EnumerateObject().Select(property => property.Name).ShouldBe(["title", "summary", "url"]);
        seasonArticle.GetProperty("title").GetString().ShouldBe("2024 Formula One World Championship");
        seasonArticle.GetProperty("url").GetString().ShouldBe("https://en.wikipedia.org/wiki/2024_Formula_One_World_Championship");
    }

    [Fact]
    public async Task Relevance_search_keeps_the_races_it_finds()
    {
        await using var app = factory.WithNetwork(new SampleHandler("e2e"));
        var client = await app.CreateClientAs("demo");

        var body = await client.GetFromJsonAsync<JsonElement>(
            $"{Season2024}&q=rain&sort=relevance", TestContext.Current.CancellationToken);

        body.GetProperty("sources").EnumerateArray()
            .Single(source => source.GetProperty("section").GetString() == "search").GetRawText()
            .ShouldBe("""{"section":"search","provider":"wikipedia","origin":null,"status":"ok","detail":null}""");
        // Wikipedia's hits for rain in 2024 include São Paulo but not Las Vegas.
        body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("round").GetInt32()).ShouldBe([21]);
    }

    [Fact]
    public async Task Concurrent_cold_requests_make_one_upstream_call_per_key()
    {
        var coldLoadCalls = await ColdLoadCallsAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var network = new SampleHandler("e2e") { Hold = release.Task };
        await using var app = factory.WithNetwork(network);
        var client = await app.CreateClientAs("demo");

        var requests = Enumerable.Range(0, 5)
            .Select(_ => client.GetAsync(Season2024, TestContext.Current.CancellationToken))
            .ToArray();
        await network.Requested.WaitAsync(TestContext.Current.CancellationToken);
        // Gives the other four requests time to reach the cache while the first one's load is held upstream.
        await Task.Delay(200, TestContext.Current.CancellationToken);
        release.SetResult();
        var responses = await Task.WhenAll(requests);

        responses.ShouldAllBe(response => response.StatusCode == HttpStatusCode.OK);
        network.Calls.ShouldBe(coldLoadCalls);
    }

    [Fact]
    public async Task One_clients_cancellation_does_not_fail_another()
    {
        var coldLoadCalls = await ColdLoadCallsAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var network = new SampleHandler("e2e") { Hold = release.Task };
        await using var app = factory.WithNetwork(network);
        var clientA = await app.CreateClientAs("demo");
        var clientB = await app.CreateClientAs("demo");

        var requestB = clientB.GetAsync(Season2024, TestContext.Current.CancellationToken);
        await network.Requested.WaitAsync(TestContext.Current.CancellationToken);
        using var cancelA = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancelA.CancelAfter(TimeSpan.FromMilliseconds(50));
        await Should.ThrowAsync<OperationCanceledException>(() => clientA.GetAsync(Season2024, cancelA.Token));
        release.SetResult();

        (await requestB).StatusCode.ShouldBe(HttpStatusCode.OK);
        network.Calls.ShouldBe(coldLoadCalls);
    }

    [Fact]
    public async Task Jolpica_failure_falls_back_to_openf1()
    {
        var network = new SampleHandler("e2e");
        network.FailHost("api.jolpi.ca", () => new HttpResponseMessage(HttpStatusCode.BadGateway));
        await using var app = factory.WithNetwork(network);
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync(Season2024, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var sources = body.GetProperty("sources");
        sources[0].GetRawText()
            .ShouldBe("""{"section":"races","provider":"openf1","origin":"fallback","status":"ok","detail":"provider error"}""");
        sources.EnumerateArray()
            .Single(source => source.GetProperty("section").GetString() == "weather").GetRawText()
            .ShouldBe("""{"section":"weather","provider":"open-meteo","origin":null,"status":"unavailable","detail":"no circuit coordinates"}""");
        // The fallback's titles are "{season} {meeting name}", which resolve to the same articles.
        sources.EnumerateArray()
            .Single(source => source.GetProperty("section").GetString() == "articles").GetRawText()
            .ShouldBe("""{"section":"articles","provider":"wikipedia","origin":null,"status":"ok","detail":null}""");
        var items = body.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("name").GetString()).ShouldBe(["São Paulo Grand Prix", "Las Vegas Grand Prix"]);
        items[0].GetProperty("winner").GetRawText()
            .ShouldBe("""{"code":"VER","name":"Max Verstappen","team":"Red Bull Racing","grid":17}""");
        // Without coordinates there is no weather model, so the track sensor decides every race.
        items.Select(item => item.GetProperty("conditions").GetProperty("basis").GetString())
            .ShouldAllBe(basis => basis == "track-sensor");
    }

    [Fact]
    public async Task OpenF1_lockout_degrades_track_only()
    {
        var network = new SampleHandler("e2e");
        network.FailHost("api.openf1.org", () => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent(
                """{"detail":"Live F1 session in progress. Global API access (including past sessions) is restricted to authenticated users until the session ends."}"""),
        });
        await using var app = factory.WithNetwork(network);
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync(Season2024, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var sources = body.GetProperty("sources").EnumerateArray().ToList();
        sources.Single(source => source.GetProperty("section").GetString() == "track").GetRawText()
            .ShouldBe("""{"section":"track","provider":"openf1","origin":null,"status":"unavailable","detail":"live session lockout"}""");
        sources.Where(source => source.GetProperty("section").GetString() != "track")
            .ShouldAllBe(source => source.GetProperty("status").GetString() == "ok");
        body.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("conditions").GetProperty("basis").GetString())
            .ShouldAllBe(basis => basis == "weather-model");
    }

    [Fact]
    public async Task Both_rate_limited_is_503_with_retry_after()
    {
        var network = new SampleHandler("e2e");
        foreach (var host in new[] { "api.jolpi.ca", "api.openf1.org" })
        {
            network.FailHost(host, () => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(29)) },
            });
        }

        await using var app = factory.WithNetwork(network);
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync(Season2024, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (response.Headers.RetryAfter?.ToString()).ShouldBe("29");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("detail").GetString().ShouldBe("Jolpica: rate limited; OpenF1 (fallback): rate limited");
    }

    private static long JolpicaRequests(string statistics)
    {
        using var json = JsonDocument.Parse(statistics);
        return json.RootElement.GetProperty("apis").EnumerateArray()
            .Single(api => api.GetProperty("name").GetString() == ApiNames.Jolpica)
            .GetProperty("totalRequests").GetInt64();
    }
}
