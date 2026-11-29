using System.Net;
using Microsoft.Extensions.Options;
using NSubstitute;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.Jolpica;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.Jolpica;

public class JolpicaRaceResultsTests
{
    private static JolpicaRaceResults Create(ScriptedHandler handler, int pageSize = 30)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ApiNames.Jolpica).Returns(_ => new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://api.jolpi.ca/ergast/f1/"),
        });
        return new JolpicaRaceResults(factory, Options.Create(new JolpicaOptions { PageSize = pageSize }));
    }

    private static ScriptedHandler TwoPages() => new ScriptedHandler()
        .Route("2024/results.json?limit=30&offset=0", (HttpStatusCode.OK, "jolpica/results-2024-o0-l30.json"))
        .Route("2024/results.json?limit=30&offset=30", (HttpStatusCode.OK, "jolpica/results-2024-o30-l30.json"));

    [Fact]
    public async Task Merges_a_race_split_across_pages()
    {
        var handler = TwoPages();

        var season = await Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        season.Year.ShouldBe(2024);
        season.Races.Select(r => r.Round).ShouldBe([1, 2, 3]);
        var saudi = season.Races[1];
        saudi.Results.Length.ShouldBe(20);
        saudi.Results.Select(r => r.PositionText).ShouldBe(
            [.. Enumerable.Range(1, 18).Select(p => p.ToString(System.Globalization.CultureInfo.InvariantCulture)), "R", "R"]);
        saudi.Results.Select(r => r.Driver.Code).ShouldBe(
        [
            "VER", "PER", "LEC", "PIA", "ALO", "RUS", "BEA", "NOR", "HAM", "HUL",
            "ALB", "MAG", "OCO", "SAR", "TSU", "RIC", "BOT", "ZHO", "STR", "GAS",
        ]);
        handler.Requests.Select(r => r.RequestUri!.PathAndQuery).Order().ShouldBe(
        [
            "/ergast/f1/2024/results.json?limit=30&offset=0",
            "/ergast/f1/2024/results.json?limit=30&offset=30",
        ]);
    }

    [Fact]
    public async Task Maps_times_coordinates_and_titles()
    {
        using var _ = new CultureScope("de-DE");

        var season = await Create(TwoPages()).GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        var bahrain = season.Races[0];
        bahrain.Name.ShouldBe("Bahrain Grand Prix");
        bahrain.ScheduledStart.ShouldBe(DateTimeOffset.Parse("2024-03-02T15:00:00Z"));
        bahrain.RaceTime.ShouldBe(TimeSpan.FromMilliseconds(5504742));
        bahrain.Circuit.Name.ShouldBe("Bahrain International Circuit");
        bahrain.Circuit.Locality.ShouldBe("Sakhir");
        bahrain.Circuit.Country.ShouldBe("Bahrain");
        bahrain.Circuit.Location.ShouldBe(new GeoPoint(26.0325, 50.5106));
        bahrain.ArticleTitle.ShouldBe("2024 Bahrain Grand Prix");
        var winner = bahrain.Results[0];
        winner.Driver.ShouldBe(new Driver("max_verstappen", "VER", "Max Verstappen"));
        winner.Team.ShouldBe("Red Bull");
        winner.Position.ShouldBe(1);
        winner.Grid.ShouldBe(1);
        winner.Outcome.ShouldBe(Outcome.Finished);
        winner.Laps.ShouldBe(57);
    }

    [Fact]
    public async Task Austin_2023_disqualifications_have_no_position()
    {
        var handler = new ScriptedHandler().Enqueue((HttpStatusCode.OK, "jolpica/results-2023-r18.json"));

        var season = await Create(handler, pageSize: 100).GetSeasonAsync(2023, TestContext.Current.CancellationToken);

        var austin = season.Races.ShouldHaveSingleItem();
        foreach (var code in new[] { "HAM", "LEC" })
        {
            var result = austin.Results.Single(r => r.Driver.Code == code);
            result.Outcome.ShouldBe(Outcome.Disqualified);
            result.Position.ShouldBeNull();
        }
    }

    [Fact]
    public async Task Empty_season_is_a_provider_error()
    {
        var handler = new ScriptedHandler().Enqueue((HttpStatusCode.OK, "jolpica/empty-season.json"));

        var exception = await Should.ThrowAsync<SourceUnavailableException>(() =>
            Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        exception.Provider.ShouldBe(ApiNames.Jolpica);
        exception.Failure.ShouldBe(SourceFailure.ProviderError);
        exception.Detail.ShouldBe("empty season");
        handler.Calls.ShouldBe(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Non_success_is_a_provider_error(HttpStatusCode status)
    {
        var handler = new ScriptedHandler().Enqueue(status);

        var exception = await Should.ThrowAsync<SourceUnavailableException>(() =>
            Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        exception.Provider.ShouldBe(ApiNames.Jolpica);
        exception.Failure.ShouldBe(SourceFailure.ProviderError);
    }

    [Fact]
    public async Task Bad_json_is_a_provider_error()
    {
        var handler = new ScriptedHandler().Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>not json</html>"),
        });

        var exception = await Should.ThrowAsync<SourceUnavailableException>(() =>
            Create(handler).GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        exception.Failure.ShouldBe(SourceFailure.ProviderError);
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var handler = new ScriptedHandler().Enqueue(HttpStatusCode.OK);

        await Should.ThrowAsync<OperationCanceledException>(() => Create(handler).GetSeasonAsync(2024, cts.Token));
    }
}
