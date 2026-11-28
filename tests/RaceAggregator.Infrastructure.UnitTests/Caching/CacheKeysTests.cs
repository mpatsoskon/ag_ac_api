using RaceAggregator.Domain.Races;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.Caching;

public sealed class CacheKeysTests
{
    [Fact]
    public void Keys_are_invariant()
    {
        using var _ = new CultureScope("el-GR");

        CacheKeys.Weather(new GeoPoint(-23.7036, -46.6997), new DateOnly(2024, 11, 2), new DateOnly(2024, 11, 4))
            .ShouldBe("v1:om:wx:-23.70:-46.70:2024-11-02:2024-11-04");
    }

    [Fact]
    public void Season_and_session_keys_have_the_documented_shape()
    {
        CacheKeys.Season(" Jolpica ", 2024).ShouldBe("v1:jolpica:season:2024");
        CacheKeys.Sessions(2024).ShouldBe("v1:openf1:sessions:2024");
        CacheKeys.Track(2024).ShouldBe("v1:openf1:track:2024");
        CacheKeys.SeasonArticle(2024).ShouldBe("v1:wiki:season:2024");
        CacheKeys.Search(2024, "  São   Paulo ").ShouldBe("v1:wiki:search:2024:são paulo");
    }

    [Fact]
    public void Page_keys_keep_title_case_and_ignore_order()
    {
        var one = CacheKeys.Pages(2024, ["2024 Brazilian Grand Prix", "2024 Monaco Grand Prix", "2024 x"]);
        var other = CacheKeys.Pages(2024, ["2024 x", "2024 Brazilian Grand Prix", "2024 Monaco Grand Prix"]);

        other.ShouldBe(one);
        one.ShouldStartWith("v1:wiki:pages:2024:");
        one.Length.ShouldBe("v1:wiki:pages:2024:".Length + 16);
        CacheKeys.Pages(2024, ["2024 x"]).ShouldNotBe(CacheKeys.Pages(2024, ["2024 X"]));
    }
}
