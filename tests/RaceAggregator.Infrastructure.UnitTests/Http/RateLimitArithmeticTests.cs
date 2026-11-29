using Microsoft.Extensions.Configuration;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.Http;

public class RateLimitArithmeticTests
{
    public static TheoryData<string, RateLimitSettings> DefaultPolicies()
    {
        var settings = DefaultSettings.Load();
        var data = new TheoryData<string, RateLimitSettings>();
        foreach (var (api, section) in new[]
        {
            (ApiNames.Jolpica, "Jolpica"),
            (ApiNames.OpenF1, "OpenF1"),
            (ApiNames.OpenMeteo, "OpenMeteo"),
            (ApiNames.Wikipedia, "Wikipedia"),
        })
        {
            data.Add(api, settings.GetSection($"Sources:{section}:RateLimit").Get<RateLimitOptions>()!.ToSettings());
        }

        return data;
    }

    [Theory, MemberData(nameof(DefaultPolicies))]   // read from the Api project's appsettings.json, not literals
    public void Default_limits_respect_each_provider(string api, RateLimitSettings limit)
    {
        var (perSecond, perMinute) = ProviderLimits.All[api];
        if (perSecond is int s) limit.WorstCaseIn(TimeSpan.FromSeconds(1)).ShouldBeLessThanOrEqualTo(s);
        if (perMinute is int m) limit.WorstCaseIn(TimeSpan.FromMinutes(1)).ShouldBeLessThanOrEqualTo(m);
    }

    // The default buckets of Jolpica, OpenF1, Open-Meteo and Wikipedia, in that order: the full bucket plus every refill that falls inside the window.
    [Theory]
    [InlineData(3, 1, 2.0, 4, 33)]
    [InlineData(2, 1, 2.3, 3, 29)]
    [InlineData(10, 5, 1.0, 15, 310)]
    [InlineData(3, 1, 1.0, 4, 63)]
    public void Worst_case_is_the_bucket_plus_the_refills_in_the_window(
        int tokenLimit, int tokensPerPeriod, double periodSeconds, int perSecond, int perMinute)
    {
        var limit = new RateLimitSettings(tokenLimit, tokensPerPeriod, periodSeconds, QueueLimit: 0);

        limit.WorstCaseIn(TimeSpan.FromSeconds(1)).ShouldBe(perSecond);
        limit.WorstCaseIn(TimeSpan.FromMinutes(1)).ShouldBe(perMinute);
    }
}
