using System.Net;
using System.Text;
using RaceAggregator.Application.Sources;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Infrastructure.OpenF1;

/// <summary>
/// Turns OpenF1's live-session 401 into a classified lockout, and its "No results found." 404 into the empty list it means.
/// It sits inside the timing handler, so the statistics and the breaker see the empty answer as a success.
/// </summary>
public sealed class OpenF1ClassificationHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.NotFound))
        {
            return response;
        }

        // ReadAsStringAsync buffers the body, so a response passed on unchanged can still be read by the caller.
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && body.Contains("Live F1 session in progress", StringComparison.Ordinal))
        {
            response.Dispose();
            throw new ClassifiedProviderException(SourceFailure.LiveSessionLockout, "Live F1 session in progress");
        }

        if (response.StatusCode == HttpStatusCode.NotFound && body.Contains("No results found.", StringComparison.Ordinal))
        {
            response.Dispose();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent("[]", Encoding.UTF8, "application/json"),
            };
        }

        return response;
    }
}
