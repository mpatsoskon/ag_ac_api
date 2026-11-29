using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Http;

public enum FaultMode { Latency, Outage }

public sealed class FaultInjectionOptions
{
    public const string SectionName = "Diagnostics:FaultInjection";

    public bool Enabled { get; set; }

    [Required]
    public string Api { get; set; } = ApiNames.OpenMeteo;

    public FaultMode Mode { get; set; } = FaultMode.Latency;

    [Range(0, 60_000)]
    public int DelayMs { get; set; } = 400;
}

/// <summary>
/// Development-only switch that slows down or fails one API's attempts. It sits inside the timing handler, so the statistics,
/// the retries and the circuit breaker see an injected fault as they would see a real one.
/// </summary>
public sealed class FaultInjectionHandler(
    string apiName,
    IOptionsMonitor<FaultInjectionOptions> options,
    TimeProvider time,
    ILogger<FaultInjectionHandler> logger) : DelegatingHandler
{
    private bool _reportedBadSettings;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var fault = CurrentFault();
        if (fault is { Mode: FaultMode.Outage })
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request };
        }

        if (fault is { Mode: FaultMode.Latency })
        {
            await Task.Delay(TimeSpan.FromMilliseconds(fault.DelayMs), time, cancellationToken);
        }

        return await base.SendAsync(request, cancellationToken);
    }

    // A mistyped edit makes every read throw, and a typo must not break every outbound call.
    private FaultInjectionOptions? CurrentFault()
    {
        try
        {
            var current = options.CurrentValue;
            _reportedBadSettings = false;
            return current.Enabled && string.Equals(current.Api, apiName, StringComparison.OrdinalIgnoreCase) ? current : null;
        }
        catch (Exception e)
        {
            if (!_reportedBadSettings)
            {
                _reportedBadSettings = true;
                logger.LogWarning(e, "The {Section} settings are invalid, so fault injection is off until they are fixed.", FaultInjectionOptions.SectionName);
            }

            return null;
        }
    }
}
