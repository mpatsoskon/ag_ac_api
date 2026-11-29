using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.OpenMeteo;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.OpenMeteo;

public class OpenMeteoWeatherTests
{
    private static readonly GeoPoint Interlagos = new(-23.7036, -46.6997);
    private static readonly DateOnly From = new(2024, 11, 2);
    private static readonly DateOnly To = new(2024, 11, 4);

    private static Func<HttpResponseMessage> Json(string body) =>
        () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static OpenMeteoWeather Create(ScriptedHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ApiNames.OpenMeteo).Returns(_ => new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://archive-api.open-meteo.com/"),
        });
        return new OpenMeteoWeather(factory);
    }

    [Fact]
    public async Task Builds_the_exact_url_under_el_GR()
    {
        var handler = new ScriptedHandler().Route("v1/archive", (HttpStatusCode.OK, "openmeteo/interlagos-2024-11-02-2024-11-04.json"));
        using var _ = new CultureScope("el-GR");

        await Create(handler).GetHourlyAsync(Interlagos, From, To, TestContext.Current.CancellationToken);

        handler.Requests.Single().RequestUri!.ToString().ShouldBe(
            "https://archive-api.open-meteo.com/v1/archive?latitude=-23.7036&longitude=-46.6997&start_date=2024-11-02&end_date=2024-11-04"
            + "&hourly=temperature_2m,precipitation,wind_speed_10m,wind_gusts_10m,weather_code&timezone=GMT&timeformat=unixtime");
    }

    [Fact]
    public async Task Maps_unix_seconds_to_utc_readings()
    {
        var handler = new ScriptedHandler().Route("v1/archive", (HttpStatusCode.OK, "openmeteo/interlagos-2024-11-02-2024-11-04.json"));

        var readings = await Create(handler).GetHourlyAsync(Interlagos, From, To, TestContext.Current.CancellationToken);

        readings.Length.ShouldBe(72);
        readings[0].Time.ShouldBe(DateTimeOffset.Parse("2024-11-02T00:00:00Z"));
        readings[0].Time.Offset.ShouldBe(TimeSpan.Zero);
        readings.Single(r => r.Time == DateTimeOffset.Parse("2024-11-03T17:00:00Z"))
            .ShouldBe(new(DateTimeOffset.Parse("2024-11-03T17:00:00Z"), 20.7, 2.5, 15.2, 26.3, 63));
    }

    [Fact]
    public async Task Missing_values_stay_null()
    {
        var handler = new ScriptedHandler().Route("v1/archive", Json(
            """{"hourly":{"time":[1730505600],"temperature_2m":[null],"precipitation":[0.0],"wind_speed_10m":[null],"wind_gusts_10m":[null],"weather_code":[null]}}"""));

        var readings = await Create(handler).GetHourlyAsync(Interlagos, From, To, TestContext.Current.CancellationToken);

        readings.ShouldBe([new(DateTimeOffset.Parse("2024-11-02T00:00:00Z"), null, 0.0, null, null, null)]);
    }

    [Fact]
    public async Task An_error_body_is_a_provider_error_and_is_not_retried()
    {
        var handler = new ScriptedHandler().Route("v1/archive", () => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"error":true,"reason":"Latitude must be in range of -90 to 90°. Given: 91.0."}"""),
        });
        var services = new ServiceCollection()
            .AddInfrastructure(DefaultSettings.Load(), new FakeEnvironment("Production"));
        services.AddHttpClient(ApiNames.OpenMeteo).ConfigurePrimaryHttpMessageHandler(() => handler);
        using var provider = services.BuildServiceProvider();

        var failure = await Should.ThrowAsync<SourceUnavailableException>(() => provider.GetRequiredService<IWeatherSource>()
            .GetHourlyAsync(new GeoPoint(91, 0), From, To, TestContext.Current.CancellationToken));

        failure.Failure.ShouldBe(SourceFailure.ProviderError);
        handler.Calls.ShouldBe(1);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"hourly":{}}""")]
    [InlineData("""{"hourly":{"time":[1730505600,1730509200],"temperature_2m":[1.0,2.0],"precipitation":[0.0,0.0],"wind_speed_10m":[1.0,2.0],"wind_gusts_10m":[1.0,2.0]}}""")]
    [InlineData("""{"hourly":{"time":[1730505600,1730509200],"temperature_2m":[1.0],"precipitation":[0.0,0.0],"wind_speed_10m":[1.0,2.0],"wind_gusts_10m":[1.0,2.0],"weather_code":[1,2]}}""")]
    public async Task A_malformed_body_is_a_provider_error(string body)
    {
        var handler = new ScriptedHandler().Route("v1/archive", Json(body));

        var failure = await Should.ThrowAsync<SourceUnavailableException>(
            () => Create(handler).GetHourlyAsync(Interlagos, From, To, TestContext.Current.CancellationToken));

        failure.Failure.ShouldBe(SourceFailure.ProviderError);
    }

    [Fact]
    public async Task One_malformed_body_leaves_the_other_races_in_a_partial_section()
    {
        var handler = new ScriptedHandler()
            .Route("v1/archive?latitude=1&", Json("{}"))
            .Route("v1/archive?latitude=2&", (HttpStatusCode.OK, "openmeteo/interlagos-2024-11-02-2024-11-04.json"));
        var enricher = new WeatherEnricher(Create(handler), new WeatherSettings(8, TimeSpan.FromSeconds(30)));
        Race Race(int round, double latitude) => new(
            2024, round, $"Round {round}", DateTimeOffset.Parse("2024-11-03T17:00:00Z"), null,
            new Circuit("Circuit", "Town", "Country", new GeoPoint(latitude, 0)), $"Round {round}", []);
        var races = new[] { Race(1, 1), Race(2, 2) };
        var context = new EnrichmentContext(
            2024,
            null,
            Task.FromResult(new Sourced<Season>(new Season(2024, [.. races]), "jolpica", DataOrigin.Primary, null)),
            TestContext.Current.CancellationToken);

        var enrichment = await enricher.EnrichAsync(context, TestContext.Current.CancellationToken);

        enrichment.Status.Status.ShouldBe(SectionState.Partial);
        enrichment.Status.Detail.ShouldBe("weather fetch failed for 1 of 2 races");
        enrichment.Contributions.Keys.ShouldBe([2]);
        var builder = new RaceRecordBuilder(races[1]);
        enrichment.Contributions[2](builder);
        builder.Hourly.Length.ShouldBe(72);
    }
}
