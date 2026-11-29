using System.Collections;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Polly.Timeout;
using RaceAggregator.Application.Sources;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.Jolpica;
using RaceAggregator.Infrastructure.OpenF1;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.Http;

public sealed class PipelineTests : IDisposable
{
    private const string Api = ApiNames.Jolpica;

    private readonly List<ServiceProvider> _providers = [];

    public static TheoryData<Exception, SourceFailure> TransientExceptions => new()
    {
        { new HttpRequestException("connection refused"), SourceFailure.ProviderError },
        // What the attempt timeout throws; the real one would need the real clock to run out.
        { new TimeoutRejectedException(), SourceFailure.Timeout },
    };

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }
    }

    [Fact]
    public async Task Short_retry_after_429_is_retried()   // real clock: costs 1 s
    {
        var (http, script) = Build(Policy(maxRetries: 2), Status429(retryAfterSeconds: 1), HttpStatusCode.OK);
        var started = Stopwatch.GetTimestamp();
        (await http.GetAsync("/x", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        // Waited for Retry-After: with the base delay at 0, losing the delay generator would retry at once.
        Stopwatch.GetElapsedTime(started).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(0.9));
        script.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task Long_retry_after_429_is_not_retried_and_keeps_the_header()
    {
        var (http, script) = Build(Policy(maxRetries: 2), Status429(retryAfterSeconds: 29));
        var ex = await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "jolpica", TestContext.Current.CancellationToken));
        ex.Failure.ShouldBe(SourceFailure.RateLimited);
        ex.RetryAfter.ShouldBe(TimeSpan.FromSeconds(29));
        script.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Breaker_counts_attempts_and_opens_inside_the_second_call()
    {
        var (http, script) = Build(Policy(maxRetries: 2), Enumerable.Repeat(HttpStatusCode.InternalServerError, 10));
        (await http.GetAsync("/x", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);   // 3 attempts
        (await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "jolpica", TestContext.Current.CancellationToken)))
            .Failure.ShouldBe(SourceFailure.CircuitOpen);   // opened after 2 more attempts
        script.Calls.ShouldBe(5);
    }

    [Fact]
    public async Task Retries_a_502_then_succeeds()
    {
        var (http, script) = Build(Policy(), HttpStatusCode.BadGateway, HttpStatusCode.OK);

        (await http.GetAsync("/x", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        script.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task Does_not_retry_a_400()
    {
        var (http, script) = Build(Policy(), HttpStatusCode.BadRequest);

        (await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "jolpica", TestContext.Current.CancellationToken)))
            .Failure.ShouldBe(SourceFailure.ProviderError);
        script.Calls.ShouldBe(1);
    }

    [Theory, MemberData(nameof(TransientExceptions))]
    public async Task Transient_exceptions_are_retried_counted_by_the_breaker_and_classified(Exception failure, SourceFailure expected)
    {
        var (http, script) = Build(Policy(maxRetries: 2), Enumerable.Repeat(failure, 10));

        (await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "jolpica", TestContext.Current.CancellationToken)))
            .Failure.ShouldBe(expected);   // 3 attempts
        (await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "jolpica", TestContext.Current.CancellationToken)))
            .Failure.ShouldBe(SourceFailure.CircuitOpen);   // opened after 2 more attempts
        script.Calls.ShouldBe(5);
    }

    [Fact]
    public async Task Live_session_lockout_is_not_retried_but_counted_by_the_breaker()
    {
        var lockout = new ClassifiedProviderException(SourceFailure.LiveSessionLockout, "Live F1 session in progress");
        var (http, script) = Build(Policy(maxRetries: 2), Enumerable.Repeat(lockout, 10));

        for (var call = 0; call < 5; call++)
        {
            (await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "openf1", TestContext.Current.CancellationToken)))
                .Failure.ShouldBe(SourceFailure.LiveSessionLockout);
        }

        (await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "openf1", TestContext.Current.CancellationToken)))
            .Failure.ShouldBe(SourceFailure.CircuitOpen);
        script.Calls.ShouldBe(5);
    }

    [Fact]
    public async Task Limiter_rejections_never_open_the_breaker()
    {
        var (http, script) = BuildWithRealLimiter(
            Policy(rateLimit: new RateLimitSettings(TokenLimit: 1, TokensPerPeriod: 1, PeriodSeconds: 3600, QueueLimit: 0)),
            HttpStatusCode.OK);
        (await http.GetAsync("/x", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);   // spends the only token

        for (var call = 0; call < 10; call++)
        {
            // An open breaker would answer before the limiter, with circuit open.
            (await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "jolpica", TestContext.Current.CancellationToken)))
                .Failure.ShouldBe(SourceFailure.RateLimited);
        }

        script.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Full_limiter_queue_is_rate_limited()
    {
        var (http, script) = BuildWithRealLimiter(
            Policy(rateLimit: new RateLimitSettings(TokenLimit: 1, TokensPerPeriod: 1, PeriodSeconds: 3600, QueueLimit: 0)),
            HttpStatusCode.OK);
        (await http.GetAsync("/x", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var ex = await Should.ThrowAsync<SourceUnavailableException>(() => http.GetJsonAsync<object>("/x", "jolpica", TestContext.Current.CancellationToken));

        ex.Failure.ShouldBe(SourceFailure.RateLimited);
        ex.RetryAfter.ShouldBe(TimeSpan.FromHours(1));
        script.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Real_limiter_queues_the_next_call()
    {
        var (http, script) = BuildWithRealLimiter(
            Policy(rateLimit: new RateLimitSettings(TokenLimit: 2, TokensPerPeriod: 1, PeriodSeconds: 3600, QueueLimit: 20)),
            HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK);
        await http.GetAsync("/x", TestContext.Current.CancellationToken);
        await http.GetAsync("/x", TestContext.Current.CancellationToken);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var third = http.GetAsync("/x", cancel.Token);

        third.IsCompleted.ShouldBeFalse();
        script.Calls.ShouldBe(2);
        await cancel.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => third);
    }

    [Fact]
    public async Task In_flight_cap_holds_the_fourth_call()
    {
        Pipe[] bodies = [new(), new(), new()];
        var (http, script) = BuildWithRealLimiter(
            Policy(rateLimit: new RateLimitSettings(TokenLimit: 1000, TokensPerPeriod: 1, PeriodSeconds: 1, QueueLimit: 10), maxInFlight: 3),
            [.. bodies, HttpStatusCode.OK]);
        var held = bodies.Select(_ => http.GetAsync("/x", TestContext.Current.CancellationToken)).ToArray();

        var fourth = http.GetAsync("/x", TestContext.Current.CancellationToken);

        script.Calls.ShouldBe(3);
        fourth.IsCompleted.ShouldBeFalse();
        await bodies[0].Writer.CompleteAsync();
        await held[0];
        (await fourth).StatusCode.ShouldBe(HttpStatusCode.OK);
        script.Calls.ShouldBe(4);

        foreach (var body in bodies.Skip(1))
        {
            await body.Writer.CompleteAsync();
        }

        await Task.WhenAll(held);
    }

    [Fact]
    public void Default_policies_are_valid()
    {
        using var services = Infrastructure();
        var handlers = services.GetRequiredService<IHttpMessageHandlerFactory>();
        var apis = services.GetServices<ExternalApiName>().Select(api => api.Value).ToList();

        apis.ShouldNotBeEmpty();
        foreach (var api in apis)
        {
            // Creating the handler builds the API's resilience pipeline, which validates every strategy's options.
            Should.NotThrow(() => handlers.CreateHandler(api), api);
        }
    }

    [Fact]
    public void Named_clients_leave_the_timeout_to_the_pipeline()
    {
        using var services = Infrastructure();
        var clients = services.GetRequiredService<IHttpClientFactory>();
        var apis = services.GetServices<ExternalApiName>().Select(api => api.Value).ToList();

        apis.ShouldNotBeEmpty();
        foreach (var api in apis)
        {
            clients.CreateClient(api).Timeout.ShouldBe(Timeout.InfiniteTimeSpan, api);
        }
    }

    [Fact]
    public void Attempt_longer_than_total_is_rejected()
    {
        Should.Throw<InvalidOperationException>(() => Register(Policy(attemptTimeout: TimeSpan.FromSeconds(31))))
            .Message.ShouldContain("total timeout");
    }

    [Fact]
    public void Breaker_sampling_shorter_than_two_attempts_is_rejected()
    {
        Should.Throw<InvalidOperationException>(() => Register(Policy(samplingDuration: TimeSpan.FromSeconds(15))))
            .Message.ShouldContain("sampling duration");
    }

    [Fact]
    public void Zero_retries_is_rejected()
    {
        Should.Throw<InvalidOperationException>(() => Register(Policy(maxRetries: 0)))
            .Message.ShouldContain("retries");
    }

    [Fact]
    public void Policy_errors_name_the_api()
    {
        Should.Throw<InvalidOperationException>(() => Register(Policy(attemptTimeout: TimeSpan.FromSeconds(31))))
            .Message.ShouldContain(Api);
    }

    [Fact]
    public void Default_settings_give_the_documented_policies()
    {
        var settings = DefaultSettings.Load();
        var sources = settings.GetSection(SourcesOptions.SectionName).Get<SourcesOptions>()!;

        settings.GetSection(JolpicaOptions.SectionName).Get<JolpicaOptions>()!.ToPolicy(sources)
            .ShouldBe(Documented(TimeSpan.FromSeconds(8), new RateLimitSettings(3, 1, 2, 20)));
        settings.GetSection(OpenF1Options.SectionName).Get<OpenF1Options>()!.ToPolicy(sources)
            .ShouldBe(Documented(TimeSpan.FromSeconds(10), new RateLimitSettings(2, 1, 2.3, 10)));
    }

    [Fact]
    public void User_agent_placeholder_fails_validation()
    {
        using var services = Infrastructure(("Sources:UserAgent", "RaceAggregator/1.0 (+https://github.com/OWNER/ag_ac_api)"));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<SourcesOptions>>().Value)
            .Message.ShouldContain("OWNER");
    }

    [Theory]
    [InlineData("Sources:CircuitBreaker:FailureRatio", "0")]
    [InlineData("Sources:CircuitBreaker:FailureRatio", "1.5")]
    [InlineData("Sources:CircuitBreaker:MinimumThroughput", "1")]
    [InlineData("Sources:CircuitBreaker:BreakDurationSeconds", "0.4")]
    public void Out_of_range_circuit_breaker_fails_validation(string key, string value)
    {
        using var services = Infrastructure((key, value));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<SourcesOptions>>().Value);
    }

    // Jolpica's defaults from appsettings.json, without the retry delay.
    private static ExternalApiPolicy Policy(
        int maxRetries = 2,
        TimeSpan? attemptTimeout = null,
        TimeSpan? samplingDuration = null,
        RateLimitSettings? rateLimit = null,
        int? maxInFlight = null) => new(
            AttemptTimeout: attemptTimeout ?? TimeSpan.FromSeconds(8),
            TotalTimeout: TimeSpan.FromSeconds(30),
            MaxRetries: maxRetries,
            RetryBaseDelay: TimeSpan.Zero,
            MaxRetryAfter: TimeSpan.FromSeconds(5),
            RateLimit: rateLimit ?? new RateLimitSettings(TokenLimit: 3, TokensPerPeriod: 1, PeriodSeconds: 2, QueueLimit: 20),
            MaxInFlight: maxInFlight,
            Breaker: new CircuitBreakerSettings(
                FailureRatio: 0.5,
                MinimumThroughput: 5,
                SamplingDuration: samplingDuration ?? TimeSpan.FromSeconds(30),
                BreakDuration: TimeSpan.FromSeconds(30)));

    // The default settings Jolpica and OpenF1 have in common.
    private static ExternalApiPolicy Documented(TimeSpan attemptTimeout, RateLimitSettings rateLimit) => new(
        AttemptTimeout: attemptTimeout,
        TotalTimeout: TimeSpan.FromSeconds(30),
        MaxRetries: 2,
        RetryBaseDelay: TimeSpan.FromSeconds(1),
        MaxRetryAfter: TimeSpan.FromSeconds(5),
        RateLimit: rateLimit,
        MaxInFlight: null,
        Breaker: new CircuitBreakerSettings(
            FailureRatio: 0.5,
            MinimumThroughput: 5,
            SamplingDuration: TimeSpan.FromSeconds(30),
            BreakDuration: TimeSpan.FromSeconds(30)));

    private static Func<HttpResponseMessage> Status429(int retryAfterSeconds) => () => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
    {
        Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds)) },
    };

    private static IHttpClientBuilder Register(ExternalApiPolicy policy) =>
        new ServiceCollection().AddExternalApi(Api, policy, (_, _) => { });

    private static ServiceProvider Infrastructure(params (string Key, string? Value)[] overrides) =>
        new ServiceCollection()
            .AddInfrastructure(DefaultSettings.Load(overrides), new FakeEnvironment("Production"))
            .BuildServiceProvider();

    private (HttpClient Http, ScriptedHandler Script) Build(ExternalApiPolicy policy, params object[] outcomes) =>
        CreateClient(policy, realLimiter: false, outcomes);

    private (HttpClient Http, ScriptedHandler Script) BuildWithRealLimiter(ExternalApiPolicy policy, params object[] outcomes) =>
        CreateClient(policy, realLimiter: true, outcomes);

    private (HttpClient Http, ScriptedHandler Script) CreateClient(ExternalApiPolicy policy, bool realLimiter, object[] outcomes)
    {
        var script = new ScriptedHandler();
        foreach (var outcome in outcomes.SelectMany(o => o is IEnumerable sequence ? sequence.Cast<object>() : [o]))
        {
            script.Enqueue(outcome);
        }

        var services = new ServiceCollection()
            .AddSingleton(Substitute.For<IRequestStatisticsStore>())
            .AddSingleton<IHostEnvironment>(new FakeEnvironment("Production"));
        services.AddOptions<SourcesOptions>().Configure(options => options.UserAgent = "tests (+https://example.test)");
        services.AddExternalApi(Api, policy, (_, client) => client.BaseAddress = new Uri("https://example.test/"))
            .ConfigurePrimaryHttpMessageHandler(() => script);
        if (!realLimiter)
        {
            // Jolpica's default bucket holds 3 tokens, and the retry and breaker tests make more attempts than that.
            services.AddKeyedSingleton<RateLimiter>(Api, (_, _) => new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
            {
                TokenLimit = 1000,
                TokensPerPeriod = 1000,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            }));
        }

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return (provider.GetRequiredService<IHttpClientFactory>().CreateClient(Api), script);
    }
}
