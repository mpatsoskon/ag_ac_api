using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Timeout;
using RaceAggregator.Application.Sources;
using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Infrastructure.Http;

public static class ExternalApiRegistration
{
    /// <summary>
    /// Registers the API's named client: total timeout, retry, circuit breaker, the API's shared rate limiter and the attempt
    /// timeout (outer to inner), then the timing handler, the Development-only fault injection, the optional classifier and the primary handler.
    /// </summary>
    public static IHttpClientBuilder AddExternalApi(
        this IServiceCollection services,
        string apiName,
        ExternalApiPolicy policy,
        Action<IServiceProvider, HttpClient> configureClient,
        Func<IServiceProvider, DelegatingHandler>? classifier = null)
    {
        try
        {
            policy.Validate();
        }
        catch (InvalidOperationException e)
        {
            throw new InvalidOperationException($"The settings of the {apiName} API are invalid: {e.Message}", e);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new ExternalApiName(apiName));
        services.AddKeyedSingleton<RateLimiter>(apiName, (_, _) => RateLimiters.Create(policy.RateLimit, policy.MaxInFlight));

        var client = services
            .AddHttpClient(apiName, (sp, http) =>
            {
                // The pipeline's total timeout is the only bound: HttpClient's 100 s default would cut a longer one short, unclassified.
                http.Timeout = Timeout.InfiniteTimeSpan;
                http.DefaultRequestHeaders.UserAgent.ParseAdd(sp.GetRequiredService<IOptions<SourcesOptions>>().Value.UserAgent);
                configureClient(sp, http);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            });

        client.AddResilienceHandler($"{apiName}-pipeline", (pipeline, context) => pipeline
            .AddTimeout(policy.TotalTimeout)
            .AddRetry(new HttpRetryStrategyOptions
            {
                // Its setter clears DelayGenerator, so it has to be set first.
                ShouldRetryAfterHeader = false,
                MaxRetryAttempts = policy.MaxRetries,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = policy.RetryBaseDelay,
                ShouldHandle = args => ValueTask.FromResult(IsRetried(args.Outcome, policy.MaxRetryAfter)),
                DelayGenerator = args => ValueTask.FromResult(RetryAfterDelay(args.Outcome, args.AttemptNumber, policy.RetryBaseDelay)),
            })
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = policy.Breaker.FailureRatio,
                MinimumThroughput = policy.Breaker.MinimumThroughput,
                SamplingDuration = policy.Breaker.SamplingDuration,
                BreakDuration = policy.Breaker.BreakDuration,
                ShouldHandle = args => ValueTask.FromResult(IsCountedByBreaker(args.Outcome)),
            })
            .AddRateLimiter(context.ServiceProvider.GetRequiredKeyedService<RateLimiter>(apiName))
            .AddTimeout(policy.AttemptTimeout));

        client.AddHttpMessageHandler(sp =>
            new TimingHandler(apiName, sp.GetRequiredService<IRequestStatisticsStore>(), sp.GetRequiredService<TimeProvider>()));
        if (classifier is not null)
        {
            client.AddHttpMessageHandler(classifier);
        }

        client.ConfigureAdditionalHttpMessageHandlers((handlers, sp) =>
        {
            if (!sp.GetRequiredService<IHostEnvironment>().IsDevelopment())
            {
                return;
            }

            var timing = handlers.Select((handler, index) => (handler, index)).First(item => item.handler is TimingHandler).index;
            handlers.Insert(timing + 1, new FaultInjectionHandler(
                apiName,
                sp.GetRequiredService<IOptionsMonitor<FaultInjectionOptions>>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<FaultInjectionHandler>>()));
        });

        return client;
    }

    private static bool IsRetried(Outcome<HttpResponseMessage> outcome, TimeSpan maxRetryAfter) => outcome switch
    {
        { Exception: HttpRequestException or TimeoutRejectedException } => true,
        { Result: { StatusCode: HttpStatusCode.TooManyRequests } tooMany } =>
            tooMany.Headers.RetryAfter?.Delta is not { } retryAfter || retryAfter <= maxRetryAfter,
        { Result: { } response } => IsServerErrorOrRequestTimeout(response.StatusCode),
        _ => false,
    };

    // Lists exactly what opens the breaker: our limiter's rejections, an open circuit and cancellations must never count.
    private static bool IsCountedByBreaker(Outcome<HttpResponseMessage> outcome) => outcome switch
    {
        { Exception: HttpRequestException or TimeoutRejectedException } => true,
        { Exception: ClassifiedProviderException { Failure: SourceFailure.LiveSessionLockout } } => true,
        { Result: { } response } => IsServerErrorOrRequestTimeout(response.StatusCode),
        _ => false,
    };

    private static bool IsServerErrorOrRequestTimeout(HttpStatusCode status) => (int)status is 408 or (>= 500 and < 600);

    // Polly doesn't pass its own backoff to the generator, so a short Retry-After is weighed against a recomputed one.
    // Null keeps Polly's backoff, with its jitter.
    private static TimeSpan? RetryAfterDelay(Outcome<HttpResponseMessage> outcome, int attemptNumber, TimeSpan baseDelay)
    {
        if (outcome.Result is not { StatusCode: HttpStatusCode.TooManyRequests } response
            || response.Headers.RetryAfter?.Delta is not { } retryAfter)
        {
            return null;
        }

        var backoff = baseDelay * Math.Pow(2, attemptNumber);
        return retryAfter > backoff ? retryAfter : backoff;
    }
}
