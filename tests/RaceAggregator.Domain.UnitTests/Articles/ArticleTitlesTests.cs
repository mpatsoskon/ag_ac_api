using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Domain.UnitTests.Articles;

public class ArticleTitlesTests
{
    [Theory]
    [InlineData("https://en.wikipedia.org/wiki/2024_S%C3%A3o_Paulo_Grand_Prix", "2024 São Paulo Grand Prix")]
    [InlineData("https://en.wikipedia.org/wiki/2022_São_Paulo_Grand_Prix", "2022 São Paulo Grand Prix")]
    [InlineData("https://en.wikipedia.org/wiki/2024_Bahrain_Grand_Prix", "2024 Bahrain Grand Prix")]
    public void Article_titles_are_decoded_and_normalised(string url, string expected) =>
        ArticleTitles.FromUrl(url).ShouldBe(expected);

    [Fact]
    public void Normalize_collapses_underscores_and_whitespace() =>
        ArticleTitles.Normalize("2024_Emilia_Romagna__Grand_Prix ").ShouldBe("2024 Emilia Romagna Grand Prix");

    [Fact]
    public void Normalize_upper_cases_only_the_first_letter() =>
        ArticleTitles.Normalize("monaco Grand Prix").ShouldBe("Monaco Grand Prix");

    [Fact]
    public void Season_article_is_the_world_championship_page() =>
        ArticleTitles.SeasonArticle(2024).ShouldBe("2024 Formula One World Championship");

    [Fact]
    public void Normalize_composes_to_NFC() =>
        ArticleTitles.Normalize("São Paulo").ShouldBe("São Paulo");

    [Fact]
    public void Hits_map_by_resolved_title_and_drop_unmatched()
    {
        var roundsByTitle = new Dictionary<string, int>
        {
            ["2024 Bahrain Grand Prix"] = 1,
            ["2024 Emilia-Romagna Grand Prix"] = 7,
        };

        ArticleTitles.MatchHits(["2024 Emilia-Romagna Grand Prix", "2023 Emilia-Romagna Grand Prix"], roundsByTitle)
            .ShouldBe([7]);
    }

    [Fact]
    public void Hits_keep_their_order_and_both_sides_are_normalised()
    {
        // The São Paulo key is decomposed and the Bahrain hit has underscores.
        var roundsByTitle = new Dictionary<string, int>
        {
            ["2024 Bahrain Grand Prix"] = 1,
            ["2024 Sa\u0303o Paulo Grand Prix"] = 21,
        };

        ArticleTitles.MatchHits(["2024 S\u00e3o Paulo Grand Prix", "2024_Bahrain_Grand_Prix"], roundsByTitle).ShouldBe([21, 1]);
    }
}
