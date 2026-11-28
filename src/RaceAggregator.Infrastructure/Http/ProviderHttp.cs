using System.Text.Json;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Infrastructure.Http;

public static class ProviderHttp
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<T> GetJsonAsync<T>(this HttpClient http, string relativeUrl, string provider, CancellationToken ct)
    {
        using var response = await http.GetAsync(relativeUrl, ct);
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
}
