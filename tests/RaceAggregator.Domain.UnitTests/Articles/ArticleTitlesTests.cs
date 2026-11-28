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
    public void Normalize_composes_to_NFC() =>
        ArticleTitles.Normalize("São Paulo").ShouldBe("São Paulo");
}
