using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using NSubstitute;
using RaceAggregator.Application.Sources;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;
using RaceAggregator.Infrastructure.Wikipedia;

namespace RaceAggregator.Infrastructure.UnitTests.Wikipedia;

public class WikipediaArticlesTests
{
    private const string PageQuery =
        "https://en.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&redirects=1&prop=extracts%7Cpageimages%7Cinfo"
        + "&exintro=1&explaintext=1&piprop=thumbnail&pithumbsize=330&inprop=url&titles=";

    private static Func<HttpResponseMessage> Json(string body) =>
        () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };

    /// <summary>A page query answer holding an existing page for each title.</summary>
    private static string Pages(IEnumerable<string> titles) => JsonSerializer.Serialize(new
    {
        query = new { pages = titles.Select(title => new { title, fullurl = $"https://en.wikipedia.org/wiki/{title}" }) },
    });

    private static WikipediaArticles Create(ScriptedHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ApiNames.Wikipedia).Returns(_ => new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://en.wikipedia.org/"),
        });
        return new WikipediaArticles(factory);
    }

    [Fact]
    public async Task Batch_maps_redirects_and_missing_pages()
    {
        var handler = new ScriptedHandler().Route("w/api.php", (HttpStatusCode.OK, "wikipedia/pages-batch.json"));

        var batch = await Create(handler).GetPagesAsync(
            2024,
            ["2024 São Paulo Grand Prix", "2024 Emilia Romagna Grand Prix", "2024 Atlantis Grand Prix"],
            TestContext.Current.CancellationToken);

        batch.Pages.Select(page => (page.RequestedTitle, page.ResolvedTitle)).ShouldBe(
        [
            ("2024 São Paulo Grand Prix", "2024 São Paulo Grand Prix"),
            ("2024 Emilia Romagna Grand Prix", "2024 Emilia-Romagna Grand Prix"),
            ("2024 Atlantis Grand Prix", "2024 Atlantis Grand Prix"),
        ]);
        var imola = batch.Pages[1].Article.ShouldNotBeNull();
        imola.Title.ShouldBe("2024 Emilia-Romagna Grand Prix");
        imola.Summary.ShouldNotBeNull().ShouldStartWith("The 2024 Emilia-Romagna Grand Prix (officially known as");
        imola.Url.ShouldBe("https://en.wikipedia.org/wiki/2024_Emilia-Romagna_Grand_Prix");
        imola.ThumbnailUrl.ShouldNotBeNull().ShouldStartWith("https://thumb.wikimedia.org/wikipedia/commons/thumb/2/22/Imola_2009.svg/");
        batch.Pages[2].Article.ShouldBeNull();
    }

    [Fact]
    public async Task Normalised_titles_map_back_to_the_requested_title()
    {
        var handler = new ScriptedHandler().Route("w/api.php", Json("""
            {"batchcomplete":true,"query":{
              "normalized":[{"fromencoded":false,"from":"2024_Emilia_Romagna_Grand_Prix","to":"2024 Emilia Romagna Grand Prix"}],
              "redirects":[{"from":"2024 Emilia Romagna Grand Prix","to":"2024 Emilia-Romagna Grand Prix"}],
              "pages":[{"title":"2024 Emilia-Romagna Grand Prix","fullurl":"https://en.wikipedia.org/wiki/2024_Emilia-Romagna_Grand_Prix"}]}}
            """));

        var batch = await Create(handler).GetPagesAsync(2024, ["2024_Emilia_Romagna_Grand_Prix"], TestContext.Current.CancellationToken);

        var page = batch.Pages.ShouldHaveSingleItem();
        (page.RequestedTitle, page.ResolvedTitle).ShouldBe(("2024_Emilia_Romagna_Grand_Prix", "2024 Emilia-Romagna Grand Prix"));
        page.Article.ShouldNotBeNull().Url.ShouldBe("https://en.wikipedia.org/wiki/2024_Emilia-Romagna_Grand_Prix");
    }

    [Fact]
    public async Task Batch_query_is_exact()
    {
        var handler = new ScriptedHandler().Route("w/api.php", (HttpStatusCode.OK, "wikipedia/pages-batch.json"));

        await Create(handler).GetPagesAsync(
            2024,
            ["2024 São Paulo Grand Prix", "2024 Emilia Romagna Grand Prix", "2024 Atlantis Grand Prix"],
            TestContext.Current.CancellationToken);

        handler.Requests.Single().RequestUri!.AbsoluteUri.ShouldBe(PageQuery
            + "2024%20S%C3%A3o%20Paulo%20Grand%20Prix%7C2024%20Emilia%20Romagna%20Grand%20Prix%7C2024%20Atlantis%20Grand%20Prix");
    }

    [Fact]
    public async Task Batches_are_chunked_by_twenty()
    {
        var handler = new ScriptedHandler().Route("w/api.php", Json("""{"query":{"pages":[]}}"""));
        var titles = Enumerable.Range(1, 24).Select(round => $"2024 Round {round} Grand Prix").ToList();

        await Create(handler).GetPagesAsync(2024, titles, TestContext.Current.CancellationToken);

        handler.Calls.ShouldBe(2);
        handler.Requests.Select(request => HttpUtility.ParseQueryString(request.RequestUri!.Query)["titles"]!.Split('|').Length)
            .ShouldBe([20, 4], ignoreOrder: true);
    }

    [Fact]
    public async Task Chunks_are_fetched_at_once_and_keep_the_request_order()
    {
        Pipe first = new();
        Pipe second = new();
        var handler = new ScriptedHandler().Enqueue(first).Enqueue(second);
        var titles = Enumerable.Range(1, 24).Select(round => $"2024 Round {round} Grand Prix").ToList();

        var fetching = Create(handler).GetPagesAsync(2024, titles, TestContext.Current.CancellationToken);
        handler.Calls.ShouldBe(2);
        await second.Writer.WriteAsync(Encoding.UTF8.GetBytes(Pages(titles.Skip(20))), TestContext.Current.CancellationToken);
        await second.Writer.CompleteAsync();
        await first.Writer.WriteAsync(Encoding.UTF8.GetBytes(Pages(titles.Take(20))), TestContext.Current.CancellationToken);
        await first.Writer.CompleteAsync();
        var batch = await fetching;

        batch.Pages.Select(page => page.RequestedTitle).ShouldBe(titles);
    }

    [Fact]
    public async Task Season_article_uses_the_page_query_with_one_title()
    {
        var handler = new ScriptedHandler().Route("w/api.php", (HttpStatusCode.OK, "wikipedia/season-2024.json"));

        var article = await Create(handler).GetSeasonArticleAsync(2024, TestContext.Current.CancellationToken);

        article.ShouldNotBeNull().Title.ShouldBe("2024 Formula One World Championship");
        article.Url.ShouldBe("https://en.wikipedia.org/wiki/2024_Formula_One_World_Championship");
        article.Summary.ShouldNotBeNull().ShouldStartWith("The 2024 FIA Formula One World Championship was");
        handler.Requests.Single().RequestUri!.AbsoluteUri.ShouldBe(PageQuery + "2024%20Formula%20One%20World%20Championship");
    }

    [Fact]
    public async Task A_missing_season_article_is_null()
    {
        var handler = new ScriptedHandler().Route("w/api.php", Json("""
            {"query":{"pages":[{"title":"2024 Formula One World Championship","missing":true,"fullurl":"https://en.wikipedia.org/wiki/2024_Formula_One_World_Championship"}]}}
            """));

        var article = await Create(handler).GetSeasonArticleAsync(2024, TestContext.Current.CancellationToken);

        article.ShouldBeNull();
    }

    [Fact]
    public async Task Search_query_is_exact()
    {
        var handler = new ScriptedHandler().Route("w/api.php", (HttpStatusCode.OK, "wikipedia/search-rain-2024.json"));

        await Create(handler).SearchSeasonRacesAsync(2024, "rain", TestContext.Current.CancellationToken);

        var uri = handler.Requests.Single().RequestUri!;
        HttpUtility.ParseQueryString(uri.Query)["srsearch"].ShouldBe("rain incategory:\"2024 Formula One races\"");
        uri.AbsoluteUri.ShouldBe("https://en.wikipedia.org/w/api.php?action=query&format=json&list=search"
            + "&srsearch=rain%20incategory%3A%222024%20Formula%20One%20races%22&srlimit=50&srprop=");
    }

    [Fact]
    public async Task Search_hits_keep_their_rank()
    {
        var handler = new ScriptedHandler().Route("w/api.php", (HttpStatusCode.OK, "wikipedia/search-rain-2024.json"));

        var hits = await Create(handler).SearchSeasonRacesAsync(2024, "rain", TestContext.Current.CancellationToken);

        hits.Length.ShouldBe(8);
        hits[..3].ShouldBe(["2024 São Paulo Grand Prix", "2024 Hungarian Grand Prix", "2024 Canadian Grand Prix"]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"error":{"code":"badvalue","info":"Unrecognized value for parameter \"prop\"."}}""")]
    [InlineData("""{"query":{}}""")]
    [InlineData("""{"query":{"pages":[{"title":"2024 Bahrain Grand Prix"}]}}""")]
    public async Task A_malformed_page_answer_is_a_provider_error(string body)
    {
        var handler = new ScriptedHandler().Route("w/api.php", Json(body));

        var failure = await Should.ThrowAsync<SourceUnavailableException>(
            () => Create(handler).GetPagesAsync(2024, ["2024 Bahrain Grand Prix"], TestContext.Current.CancellationToken));

        failure.Failure.ShouldBe(SourceFailure.ProviderError);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"query":{}}""")]
    public async Task A_malformed_search_answer_is_a_provider_error(string body)
    {
        var handler = new ScriptedHandler().Route("w/api.php", Json(body));

        var failure = await Should.ThrowAsync<SourceUnavailableException>(
            () => Create(handler).SearchSeasonRacesAsync(2024, "rain", TestContext.Current.CancellationToken));

        failure.Failure.ShouldBe(SourceFailure.ProviderError);
    }
}
