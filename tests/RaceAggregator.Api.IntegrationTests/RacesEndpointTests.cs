using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using RaceAggregator.Api.IntegrationTests.TestDoubles;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class RacesEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static ApiFactory WithResults(ApiFactory factory, Task<Season> season)
    {
        var source = Substitute.For<IRaceResultsSource>();
        source.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(season);
        return factory.WithServices(services => services.AddKeyedSingleton<IRaceResultsSource>("cached-jolpica", source));
    }

    // Modelled on the 2024 São Paulo GP: VER wins from 17th, NOR starts first and finishes sixth, SAI retires.
    // The start is given in local time and with a fraction of a second, to show both are normalised.
    private static Race SaoPaulo() => new(
        2024,
        21,
        "São Paulo Grand Prix",
        new DateTimeOffset(2024, 11, 3, 14, 0, 0, 600, TimeSpan.FromHours(-3)),
        TimeSpan.FromMilliseconds(7_614_430),
        new Circuit("Autódromo José Carlos Pace", "São Paulo", "Brazil", new GeoPoint(-23.7036, -46.6997)),
        "2024 São Paulo Grand Prix",
        [
            Finisher("max_verstappen", "VER", "Max Verstappen", "Red Bull", position: 1, grid: 17),
            Finisher("ocon", "OCO", "Esteban Ocon", "Alpine F1 Team", position: 2, grid: 4),
            Finisher("norris", "NOR", "Lando Norris", "McLaren", position: 6, grid: 1),
            new RaceResult(new Driver("sainz", "SAI", "Carlos Sainz"), "Ferrari", null, "R", 20, Outcome.Retired, "Accident", 39),
        ]);

    private static RaceResult Finisher(string id, string code, string name, string team, int position, int grid) =>
        new(new Driver(id, code, name), team, position, position.ToString(CultureInfo.InvariantCulture), grid,
            Outcome.Finished, "Finished", 69);

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(property => property.Name)];

    [Fact]
    public async Task Returns_the_spec_shape()
    {
        await using var app = WithResults(factory, Task.FromResult(new Season(2024, [SaoPaulo()])));
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync("/api/races?season=2024", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Names(body).ShouldBe(["season", "sources", "wetVsDry", "page", "pageSize", "totalItems", "totalPages", "items", "seasonArticle"]);
        body.GetProperty("season").GetInt32().ShouldBe(2024);
        // The network fake has no OpenF1, Open-Meteo or Wikipedia sample, so those sections are unavailable while the races still arrive.
        body.GetProperty("sources").EnumerateArray().Select(source => source.GetRawText()).ShouldBe(
        [
            """{"section":"races","provider":"jolpica","origin":"primary","status":"ok","detail":null}""",
            """{"section":"track","provider":"openf1","origin":null,"status":"unavailable","detail":"provider error"}""",
            """{"section":"weather","provider":"open-meteo","origin":null,"status":"unavailable","detail":"provider error"}""",
            """{"section":"articles","provider":"wikipedia","origin":null,"status":"unavailable","detail":"provider error"}""",
        ]);
        body.GetProperty("seasonArticle").ValueKind.ShouldBe(JsonValueKind.Null);
        var comparison = body.GetProperty("wetVsDry");
        Names(comparison).ShouldBe(["racesWithoutConditions", "wet", "dry"]);
        comparison.GetProperty("racesWithoutConditions").GetInt32().ShouldBe(1);
        Names(comparison.GetProperty("wet")).ShouldBe(
        [
            "races", "averagePlacesMoved", "averageRetirements", "firstOnGridWinRate", "averageWinnerGrid",
            "averageSafetyCarPeriods", "racesWithTrackData", "smallSample",
        ]);
        comparison.GetProperty("wet").GetRawText().ShouldBe(
            """{"races":0,"averagePlacesMoved":null,"averageRetirements":null,"firstOnGridWinRate":null,"averageWinnerGrid":null,"averageSafetyCarPeriods":null,"racesWithTrackData":0,"smallSample":true}""");
        (body.GetProperty("page").GetInt32(), body.GetProperty("pageSize").GetInt32(),
            body.GetProperty("totalItems").GetInt32(), body.GetProperty("totalPages").GetInt32()).ShouldBe((1, 25, 1, 1));

        var item = body.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        Names(item).ShouldBe(
        [
            "round", "name", "start", "scheduledStart", "circuit", "winner", "firstOnGrid", "biggestGain",
            "averagePlacesMoved", "retirements", "track", "weather", "conditions", "article",
        ]);
        item.GetProperty("round").GetInt32().ShouldBe(21);
        item.GetProperty("name").GetString().ShouldBe("São Paulo Grand Prix");
        item.GetProperty("start").GetString().ShouldBe("2024-11-03T17:00:01Z");
        item.GetProperty("scheduledStart").GetString().ShouldBe("2024-11-03T17:00:01Z");
        var circuit = item.GetProperty("circuit");
        Names(circuit).ShouldBe(["name", "locality", "country"]);
        (circuit.GetProperty("name").GetString(), circuit.GetProperty("locality").GetString(), circuit.GetProperty("country").GetString())
            .ShouldBe(("Autódromo José Carlos Pace", "São Paulo", "Brazil"));
        item.GetProperty("winner").GetRawText()
            .ShouldBe("""{"code":"VER","name":"Max Verstappen","team":"Red Bull","grid":17}""");
        item.GetProperty("firstOnGrid").GetRawText()
            .ShouldBe("""{"code":"NOR","name":"Lando Norris","team":"McLaren"}""");
        item.GetProperty("biggestGain").GetRawText()
            .ShouldBe("""{"code":"VER","name":"Max Verstappen","grid":17,"position":1,"placesGained":16}""");
        item.GetProperty("averagePlacesMoved").GetDouble().ShouldBe(7.67);
        item.GetProperty("retirements").GetInt32().ShouldBe(1);
        foreach (var missing in new[] { "track", "weather", "conditions", "article" })
        {
            item.GetProperty(missing).ValueKind.ShouldBe(JsonValueKind.Null, missing);
        }
    }

    [Theory]
    [InlineData("/api/races")]
    [InlineData("/api/races?season=abc")]
    [InlineData("/api/races?season=2024&page=x")]
    [InlineData("/api/races?season=2024&conditions=snow")]
    public async Task Bad_input_is_400_in_development(string url)
    {
        var client = await factory.CreateClientAs("demo");

        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(SourceFailure.ProviderError, null, null)]
    [InlineData(SourceFailure.RateLimited, 29, "29")]
    [InlineData(SourceFailure.RateLimited, null, "60")]
    public async Task Both_providers_down_is_503_with_both_reasons(
        SourceFailure jolpica, int? retryAfterSeconds, string? expectedRetryAfter)
    {
        var retryAfter = retryAfterSeconds is null ? (TimeSpan?)null : TimeSpan.FromSeconds(retryAfterSeconds.Value);
        await using var app = WithResults(factory,
            Task.FromException<Season>(new SourceUnavailableException("jolpica", jolpica, retryAfter: retryAfter)));
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync("/api/races?season=2024", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (response.Headers.RetryAfter?.ToString()).ShouldBe(expectedRetryAfter);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("title").GetString().ShouldBe("Race results unavailable");
        body.GetProperty("detail").GetString()
            .ShouldBe($"Jolpica: {SourceFailureText.Describe(jolpica)}; OpenF1 (fallback): provider error");
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, null, null)]
    [InlineData(HttpStatusCode.TooManyRequests, 29, "29")]
    [InlineData(HttpStatusCode.TooManyRequests, null, "60")]
    public async Task Search_failure_is_503(HttpStatusCode wikipedia, int? retryAfterSeconds, string? expectedRetryAfter)
    {
        var network = new SampleHandler();
        network.FailHost("en.wikipedia.org", () => new HttpResponseMessage(wikipedia)
        {
            Headers = { RetryAfter = retryAfterSeconds is null ? null : new RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds.Value)) },
        });
        await using var app = WithResults(factory, Task.FromResult(new Season(2024, [SaoPaulo()]))).WithNetwork(network);
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync("/api/races?season=2024&q=rain", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (response.Headers.RetryAfter?.ToString()).ShouldBe(expectedRetryAfter);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("title").GetString().ShouldBe("Wikipedia search unavailable");
        body.GetProperty("detail").GetString().ShouldBe("Retry without q.");
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Relevance_without_q_is_400()
    {
        var client = await factory.CreateClientAs("demo");

        var response = await client.GetAsync("/api/races?season=2024&sort=relevance", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("errors").GetProperty("sort").EnumerateArray().Select(error => error.GetString())
            .ShouldBe(["sort=relevance needs q."]);
    }

    [Fact]
    public async Task Requires_a_token()
    {
        var response = await factory.CreateClient().GetAsync("/api/races?season=2024", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task OpenApi_lists_camel_case_parameters_with_types()
    {
        var document = await factory.CreateClient()
            .GetFromJsonAsync<JsonElement>("/openapi/v1.json", TestContext.Current.CancellationToken);

        var parameters = document.GetProperty("paths").GetProperty("/api/races").GetProperty("get")
            .GetProperty("parameters").EnumerateArray()
            .ToDictionary(parameter => parameter.GetProperty("name").GetString()!);
        parameters.Keys.ShouldBe(["season", "conditions", "winner", "from", "to", "q", "sort", "page", "pageSize"]);
        parameters.Values.ShouldAllBe(parameter => !string.IsNullOrWhiteSpace(parameter.GetProperty("description").GetString()));
        parameters
            .Where(parameter => parameter.Value.TryGetProperty("required", out var required) && required.GetBoolean())
            .Select(parameter => parameter.Key)
            .ShouldBe(["season"]);
        foreach (var integer in new[] { "season", "page", "pageSize" })
        {
            var schema = parameters[integer].GetProperty("schema");
            schema.GetProperty("type").GetString().ShouldBe("integer", integer);
            schema.TryGetProperty("pattern", out _).ShouldBeFalse(integer);
        }

        Values(parameters["conditions"]).ShouldBe(["wet", "dry"]);
        Values(parameters["sort"]).ShouldContain("date");
        Values(parameters["sort"]).ShouldContain("-safetyCarPeriods");
        Values(parameters["sort"]).ShouldContain("relevance");

        static string?[] Values(JsonElement parameter) =>
            [.. parameter.GetProperty("schema").GetProperty("enum").EnumerateArray().Select(value => value.GetString())];
    }

    [Theory]
    [InlineData("Seasons:Min", "2004")]
    [InlineData("Conditions:TrackWetMinShare", "0")]
    [InlineData("Conditions:TrackWetMinShare", "1.5")]
    [InlineData("Conditions:ModelWetMinMm", "-0.1")]
    [InlineData("Conditions:MinWindowMinutes", "0")]
    [InlineData("Conditions:DefaultRaceMinutes", "0")]
    [InlineData("Conditions:SmallSampleBelow", "0")]
    [InlineData("Sources:OpenF1:FirstSeason", "2017")]
    [InlineData("Enrichment:TrackTimeLimitSeconds", "0")]
    [InlineData("Enrichment:ArticlesTimeLimitSeconds", "0")]
    [InlineData("Sources:Wikipedia:MaxInFlight", "0")]
    public void Nonsense_settings_fail_to_start(string key, string value)
    {
        using var broken = factory.WithSettings(new Dictionary<string, string?> { [key] = value });

        Should.Throw<OptionsValidationException>(() => broken.CreateClient());
    }
}
