using System.Net;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RaceAggregator.Application.Sources;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.OpenF1;

/// <summary>The OpenF1 client as the app registers it, with the network, the limiter and the statistics store replaced.</summary>
public sealed class OpenF1ClassificationTests : IDisposable
{
    private readonly IRequestStatisticsStore _store = Substitute.For<IRequestStatisticsStore>();
    private readonly List<ServiceProvider> _providers = [];

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }
    }

    [Fact]
    public async Task No_results_404_becomes_an_empty_list_and_a_success()
    {
        var (http, script) = Build((HttpStatusCode.NotFound, "openf1/no-results.json"));

        var rows = await http.GetJsonAsync<List<JsonElement>>(
            "race_control?session_key=9636&flag=RED", ApiNames.OpenF1, TestContext.Current.CancellationToken);

        rows.ShouldBeEmpty();
        script.Calls.ShouldBe(1);
        _store.Received(1).Record(ApiNames.OpenF1, Arg.Any<TimeSpan>(), false);
    }

    [Fact]
    public async Task Lockout_401_is_classified_not_retried_and_counted_by_the_breaker()
    {
        var (http, script) = Build((HttpStatusCode.Unauthorized, "openf1/lockout.json"));

        for (var call = 0; call < 5; call++)
        {
            (await Should.ThrowAsync<SourceUnavailableException>(() => GetSessionsAsync(http)))
                .Failure.ShouldBe(SourceFailure.LiveSessionLockout);
        }

        (await Should.ThrowAsync<SourceUnavailableException>(() => GetSessionsAsync(http)))
            .Failure.ShouldBe(SourceFailure.CircuitOpen);
        script.Calls.ShouldBe(5);
        _store.Received(5).Record(ApiNames.OpenF1, Arg.Any<TimeSpan>(), true);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Other_401_and_404_bodies_stay_provider_errors(HttpStatusCode status)
    {
        var (http, _) = Build(() => new HttpResponseMessage(status) { Content = new StringContent("""{"detail":"Not Found"}""") });

        (await Should.ThrowAsync<SourceUnavailableException>(() => GetSessionsAsync(http)))
            .Failure.ShouldBe(SourceFailure.ProviderError);
    }

    private static Task<List<JsonElement>> GetSessionsAsync(HttpClient http) =>
        http.GetJsonAsync<List<JsonElement>>("sessions?year=2024", ApiNames.OpenF1, TestContext.Current.CancellationToken);

    private (HttpClient Http, ScriptedHandler Script) Build(object outcome)
    {
        var script = new ScriptedHandler().Route("v1/", outcome);
        var services = new ServiceCollection()
            .AddInfrastructure(DefaultSettings.Load(), new FakeEnvironment("Production"))
            .AddSingleton(_store);
        services.AddHttpClient(ApiNames.OpenF1).ConfigurePrimaryHttpMessageHandler(() => script);
        // The configured bucket holds 2 tokens, and the breaker test makes 6 calls.
        services.AddKeyedSingleton<RateLimiter>(ApiNames.OpenF1, (_, _) => new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = 1000,
            TokensPerPeriod = 1000,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        }));

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return (provider.GetRequiredService<IHttpClientFactory>().CreateClient(ApiNames.OpenF1), script);
    }
}
