using System.Globalization;
using RaceAggregator.Application.Races;
using RaceAggregator.Domain.Conditions;

namespace RaceAggregator.Application.UnitTests.Races;

public class RacesRequestParserTests
{
    private const string SortMessage =
        "sort must be one of date, relevance, rainfall, rainShare, placesMoved, retirements, winnerGrid, safetyCarPeriods, with a leading - for descending.";

    private const string TermMessage = "q may contain letters, digits, spaces, apostrophes and hyphens between letters.";

    private static readonly GetRacesQuery Season2024 = new(2024, null, null, null, null, null, null, null, null);

    private static (RacesRequest? Request, IReadOnlyDictionary<string, string[]> Errors) Parse(
        GetRacesQuery query, DateOnly? todayUtc = null) =>
        RacesRequestParser.Parse(query, todayUtc ?? new DateOnly(2026, 11, 28), minSeason: 2007);

    private static DateOnly? Date(string? text) =>
        text is null ? null : DateOnly.Parse(text, CultureInfo.InvariantCulture);

    [Fact]
    public void Loose_values_are_normalised()
    {
        var (request, errors) = Parse(Season2024 with { Conditions = " Wet ", Sort = "-PlacesMoved", Winner = " ver " });

        errors.ShouldBeEmpty();
        request.ShouldBe(new RacesRequest(
            2024, WetDry.Wet, "VER", null, null, null, new SortSpec(SortField.PlacesMoved, Descending: true), 1, 25));
        Parse(Season2024 with { Sort = " date " }).Request.ShouldNotBeNull()
            .Sort.ShouldBe(new SortSpec(SortField.Date, Descending: false));
    }

    [Theory]
    [InlineData(2026, null, null, null, null, "season", "season must be between 2007 and 2025.")]
    [InlineData(2006, null, null, null, null, "season", "season must be between 2007 and 2025.")]
    [InlineData(null, null, null, null, null, "season", "season is required.")]
    [InlineData(2024, 0, null, null, null, "page", "page must be 1 or more.")]
    [InlineData(2024, null, 0, null, null, "pageSize", "pageSize must be between 1 and 50.")]
    [InlineData(2024, null, 51, null, null, "pageSize", "pageSize must be between 1 and 50.")]
    [InlineData(2024, null, null, "2024-06-02", "2024-06-01", "from", "from must not be later than to.")]
    public void Out_of_range_values_are_rejected(
        int? season, int? page, int? pageSize, string? from, string? to, string key, string message)
    {
        var (request, errors) = Parse(new GetRacesQuery(season, null, null, Date(from), Date(to), null, null, page, pageSize));

        request.ShouldBeNull();
        errors.Keys.ShouldBe([key]);
        errors[key].ShouldBe([message]);
    }

    [Theory]
    [InlineData("snow", null, null, null, "conditions", "conditions must be wet or dry.")]
    [InlineData(null, "VE", null, null, "winner", "winner must be a three-letter driver code, e.g. VER.")]
    [InlineData(null, "V3R", null, null, "winner", "winner must be a three-letter driver code, e.g. VER.")]
    [InlineData(null, "VERS", null, null, "winner", "winner must be a three-letter driver code, e.g. VER.")]
    [InlineData(null, null, "speed", null, "sort", SortMessage)]
    [InlineData(null, null, "relevance", null, "sort", "sort=relevance needs q.")]
    [InlineData(null, null, "--date", null, "sort", SortMessage)]
    [InlineData(null, null, null, "   ", "q", "q must not be blank.")]
    public void Unknown_values_are_rejected(
        string? conditions, string? winner, string? sort, string? q, string key, string message)
    {
        var (request, errors) = Parse(Season2024 with { Conditions = conditions, Winner = winner, Sort = sort, Q = q });

        request.ShouldBeNull();
        errors.Keys.ShouldBe([key]);
        errors[key].ShouldBe([message]);
    }

    [Theory]
    [InlineData(2007)]
    [InlineData(2025)]
    public void Seasons_from_the_minimum_to_last_year_are_valid(int season)
    {
        Parse(Season2024 with { Season = season }).Request.ShouldNotBeNull().Season.ShouldBe(season);
    }

    [Fact]
    public void Season_becomes_valid_on_1_January()
    {
        var query = Season2024 with { Season = 2026 };

        Parse(query, todayUtc: new DateOnly(2026, 12, 31)).Errors.Keys.ShouldBe(["season"]);
        Parse(query, todayUtc: new DateOnly(2027, 1, 1)).Request.ShouldNotBeNull().Season.ShouldBe(2026);
    }

    [Theory]
    [InlineData("S\u00e3o Paulo", "s\u00e3o paulo")]
    [InlineData("Sa\u0303o Paulo", "s\u00e3o paulo")]   // decomposed, as some keyboards send it
    [InlineData("Hamilton's", "hamilton's")]
    [InlineData("rain-soaked", "rain-soaked")]
    [InlineData("Rain AND Crash", "rain and crash")]
    [InlineData("  rain  ", "rain")]
    [InlineData("-rain", null)]
    [InlineData("rain-", null)]
    [InlineData("rain--soaked", null)]
    [InlineData("insource:x", null)]
    [InlineData("\"x\"", null)]
    public void Q_accepts_unicode_and_apostrophes_and_rejects_operators(string q, string? term)
    {
        var (request, errors) = Parse(Season2024 with { Q = q });

        if (term is null)
        {
            request.ShouldBeNull();
            errors.Keys.ShouldBe(["q"]);
            errors["q"].ShouldBe([TermMessage]);
        }
        else
        {
            errors.ShouldBeEmpty();
            request.ShouldNotBeNull().Term.ShouldBe(term);
        }
    }

    [Fact]
    public void Q_is_at_most_100_characters()
    {
        Parse(Season2024 with { Q = new string('a', 100) }).Request.ShouldNotBeNull();
        Parse(Season2024 with { Q = new string('a', 101) }).Errors["q"].ShouldBe(["q must be at most 100 characters."]);
    }

    [Fact]
    public void Relevance_with_q_sorts_both_ways()
    {
        Parse(Season2024 with { Q = "rain", Sort = "relevance" }).Request.ShouldNotBeNull()
            .Sort.ShouldBe(new SortSpec(SortField.Relevance, Descending: false));
        Parse(Season2024 with { Q = "rain", Sort = " -Relevance " }).Request.ShouldNotBeNull()
            .Sort.ShouldBe(new SortSpec(SortField.Relevance, Descending: true));
    }
}
