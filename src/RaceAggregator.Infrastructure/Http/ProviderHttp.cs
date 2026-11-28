using System.Net;
using System.Text.Json;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Infrastructure.Http;

public static class ProviderHttp
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<T> GetJsonAsync<T>(this HttpClient http, string relativeUrl, string provider, CancellationToken ct)
    {
        using var response = await SendAsync(http, relativeUrl, provider, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new SourceUnavailableException(
                provider, SourceFailure.RateLimited, "HTTP 429", response.Headers.RetryAfter?.Delta);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new SourceUnavailableException(provider, SourceFailure.ProviderError, $"HTTP {(int)response.StatusCode}");
        }

        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            return JsonSerializer.Deserialize<T>(body, Json)
                ?? throw new SourceUnavailableException(provider, SourceFailure.ProviderError, "empty body");
        }
        catch (JsonException e)
        {
            throw new SourceUnavailableException(provider, SourceFailure.ProviderError, "invalid JSON", inner: e);
        }
    }

    // An OperationCanceledException is not caught: the caller's cancellation is rethrown, never classified.
    private static async Task<HttpResponseMessage> SendAsync(HttpClient http, string relativeUrl, string provider, CancellationToken ct)
    {
        try
        {
            return await http.GetAsync(relativeUrl, ct);
        }
        catch (ClassifiedProviderException e)
        {
            throw new SourceUnavailableException(provider, e.Failure, e.Message, inner: e);
        }
        catch (BrokenCircuitException e)
        {
            throw new SourceUnavailableException(provider, SourceFailure.CircuitOpen, inner: e);
        }
        catch (TimeoutRejectedException e)
        {
            throw new SourceUnavailableException(provider, SourceFailure.Timeout, inner: e);
        }
        catch (RateLimiterRejectedException e)
        {
            throw new SourceUnavailableException(provider, SourceFailure.RateLimited, retryAfter: e.RetryAfter, inner: e);
        }
        catch (HttpRequestException e)
        {
            throw new SourceUnavailableException(provider, SourceFailure.ProviderError, e.Message, inner: e);
        }
    }
}
