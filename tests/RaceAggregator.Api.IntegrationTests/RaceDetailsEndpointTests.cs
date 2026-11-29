using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RaceAggregator.Api.IntegrationTests.TestDoubles;
using RaceAggregator.Application.Ports;
using RaceAggregator.Domain.Races;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class RaceDetailsEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(property => property.Name)];

    private static RaceResult Result(
        string code, int? position, string positionText, int? grid, Outcome outcome, string? status) =>
        new(new Driver(code.ToLowerInvariant(), code, $"Driver {code}"), $"Team {code}", position, positionText, grid, outcome, status, 50);

    [Fact]
    public async Task Returns_the_spec_shape()
    {
        await using var app = factory.WithNetwork(new SampleHandler("e2e"));
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync("/api/races/2024/21", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Names(body).ShouldBe(
        [
            "round", "name", "start", "scheduledStart", "circuit", "winner", "firstOnGrid", "biggestGain",
            "averagePlacesMoved", "retirements", "track", "weather", "conditions", "article",
            "classification", "raceControl", "sources",
        ]);
        body.GetProperty("round").GetInt32().ShouldBe(21);
        body.GetProperty("sources").EnumerateArray()
            .Select(source => (source.GetProperty("section").GetString(), source.GetProperty("status").GetString()))
            .ShouldBe([("races", "ok"), ("track", "ok"), ("weather", "ok"), ("articles", "ok")]);

        var classification = body.GetProperty("classification").EnumerateArray().ToList();
        Names(classification[0]).ShouldBe(
        [
            "position", "positionText", "driver", "team", "grid", "pitLaneStart", "placesGained", "outcome", "status", "laps",
        ]);
        Names(classification[0].GetProperty("driver")).ShouldBe(["code", "name"]);
        classification[0].GetProperty("driver").GetProperty("code").GetString().ShouldBe("VER");
        classification[0].GetProperty("grid").GetInt32().ShouldBe(17);
        classification[0].GetProperty("placesGained").GetInt32().ShouldBe(16);
        classification[0].GetProperty("pitLaneStart").GetBoolean().ShouldBeFalse();

        var events = body.GetProperty("raceControl").EnumerateArray().ToList();
        Names(events[0]).ShouldBe(["time", "lap", "kind", "message"]);
        events.Select(e => e.GetProperty("kind").GetString()).ShouldContain("red-flag");

        Names(body.GetProperty("track")).ShouldBe(
        [
            "rainShare", "safetyCars", "virtualSafetyCars", "redFlags", "rainReadings", "readings", "firstRainAt", "lastRainAt",
        ]);
        var track = body.GetProperty("track");
        track.GetProperty("readings").GetInt32().ShouldBe(127);
        track.GetProperty("rainReadings").GetInt32().ShouldBe(97);

        var weather = body.GetProperty("weather");
        Names(weather).ShouldBe(["temperatureC", "precipitationMm", "maxWindKmh", "maxGustKmh", "hourly"]);
        var hourly = weather.GetProperty("hourly").EnumerateArray().ToList();
        Names(hourly[0]).ShouldBe(["time", "temperatureC", "precipitationMm", "windKmh", "gustKmh", "weatherCode"]);
        var times = hourly.Select(reading => reading.GetProperty("time").GetDateTime()).ToList();
        var start = body.GetProperty("start").GetDateTime();
        times.ShouldBe([.. times.Order()]);
        times[0].ShouldBeGreaterThanOrEqualTo(start.AddHours(-1));
        times[0].ShouldBeLessThan(start);
        // The race ends after its last rainy reading, and the hourly readings run on past the end.
        times[^1].ShouldBeGreaterThan(track.GetProperty("lastRainAt").GetDateTime());
    }

    [Fact]
    public async Task Unknown_round_is_404()
    {
        await using var app = factory.WithNetwork(new SampleHandler("e2e"));
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync("/api/races/2024/25", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("title").GetString().ShouldBe("Race not found");
        body.GetProperty("detail").GetString().ShouldBe("Season 2024 has no round 25.");
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("/api/races/2024/abc")]
    [InlineData("/api/races/abc/21")]
    public async Task Malformed_round_is_400(string url)
    {
        var client = await factory.CreateClientAs("demo");

        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("/api/races/2024/31", "round")]
    [InlineData("/api/races/2006/1", "season")]
    public async Task Out_of_range_values_are_400_naming_the_parameter(string url, string parameter)
    {
        var client = await factory.CreateClientAs("demo");

        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Names(body.GetProperty("errors")).ShouldBe([parameter]);
    }

    [Fact]
    public async Task OpenApi_lists_season_and_round_as_integers()
    {
        var document = await factory.CreateClient()
            .GetFromJsonAsync<JsonElement>("/openapi/v1.json", TestContext.Current.CancellationToken);

        var parameters = document.GetProperty("paths").GetProperty("/api/races/{season}/{round}").GetProperty("get")
            .GetProperty("parameters").EnumerateArray()
            .ToDictionary(parameter => parameter.GetProperty("name").GetString()!);
        parameters.Keys.ShouldBe(["season", "round"]);
        foreach (var (name, parameter) in parameters)
        {
            var schema = parameter.GetProperty("schema");
            schema.GetProperty("type").GetRawText().ShouldBe("\"integer\"", name);
            schema.TryGetProperty("pattern", out _).ShouldBeFalse(name);
        }
    }

    [Fact]
    public async Task Classification_is_in_finishing_order_with_unclassified_drivers_last()
    {
        var race = new Race(
            2024, 5, "Test Grand Prix", new DateTimeOffset(2024, 6, 2, 13, 0, 0, TimeSpan.Zero), null,
            new Circuit("Circuit", "Town", "Country", null), "2024 Test Grand Prix",
            [
                Result("DSQ", null, "D", 3, Outcome.Disqualified, "Disqualified"),
                Result("BBB", 2, "2", 0, Outcome.Finished, "Finished"),
                Result("RET", null, "R", 4, Outcome.Retired, "Engine"),
                Result("AAA", 1, "1", 2, Outcome.Finished, "Finished"),
                Result("DNS", null, "W", 0, Outcome.DidNotStart, null),
                Result("CCC", 3, "3", 1, Outcome.Finished, "+1 Lap"),
            ]);
        var source = Substitute.For<IRaceResultsSource>();
        source.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(new Season(2024, [race]));
        await using var app = factory.WithServices(services => services.AddKeyedSingleton("cached-jolpica", source));
        var client = await app.CreateClientAs("demo");

        var body = await client.GetFromJsonAsync<JsonElement>("/api/races/2024/5", TestContext.Current.CancellationToken);

        var classification = body.GetProperty("classification").EnumerateArray().ToList();
        classification.Select(entry => entry.GetProperty("driver").GetProperty("code").GetString())
            .ShouldBe(["AAA", "BBB", "CCC", "DSQ", "RET", "DNS"]);
        classification.Select(entry => entry.GetProperty("pitLaneStart").GetBoolean())
            .ShouldBe([false, true, false, false, false, false]);
        // Grid 0 counts behind the five cars that started, so BBB gained 3 places.
        classification.Select(entry => entry.GetProperty("placesGained").ValueKind)
            .ShouldBe([JsonValueKind.Number, JsonValueKind.Number, JsonValueKind.Number,
                JsonValueKind.Null, JsonValueKind.Null, JsonValueKind.Null]);
        classification[1].GetProperty("placesGained").GetInt32().ShouldBe(3);
        classification[3].GetProperty("outcome").GetString().ShouldBe("disqualified");
        classification[5].GetProperty("outcome").GetString().ShouldBe("did-not-start");
        classification[5].GetProperty("status").ValueKind.ShouldBe(JsonValueKind.Null);
        body.GetProperty("raceControl").GetArrayLength().ShouldBe(0);
        body.GetProperty("track").ValueKind.ShouldBe(JsonValueKind.Null);
        body.GetProperty("weather").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_result_row_sent_twice_still_maps()
    {
        var race = new Race(
            2024, 5, "Test Grand Prix", new DateTimeOffset(2024, 6, 2, 13, 0, 0, TimeSpan.Zero), null,
            new Circuit("Circuit", "Town", "Country", null), "2024 Test Grand Prix",
            [
                Result("AAA", 1, "1", 2, Outcome.Finished, "Finished"),
                Result("AAA", 1, "1", 2, Outcome.Finished, "Finished"),
            ]);
        var source = Substitute.For<IRaceResultsSource>();
        source.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(new Season(2024, [race]));
        await using var app = factory.WithServices(services => services.AddKeyedSingleton("cached-jolpica", source));
        var client = await app.CreateClientAs("demo");

        var response = await client.GetAsync("/api/races/2024/5", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("classification").EnumerateArray()
            .Select(entry => entry.GetProperty("placesGained").GetInt32())
            .ShouldBe([1, 1]);
    }
}
