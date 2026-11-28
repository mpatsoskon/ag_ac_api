using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Infrastructure.Http;

/// <summary>Records each attempt's duration, body included, and whether it failed, for the request statistics.</summary>
public sealed class TimingHandler(string apiName, IRequestStatisticsStore store, TimeProvider time) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var start = time.GetTimestamp();
        HttpResponseMessage? response = null;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
            await response.Content.LoadIntoBufferAsync(cancellationToken);
        }
        catch
        {
            response?.Dispose();
            store.Record(apiName, time.GetElapsedTime(start), failed: true);
            throw;
        }

        store.Record(apiName, time.GetElapsedTime(start), failed: !response.IsSuccessStatusCode);
        return response;
    }
}
