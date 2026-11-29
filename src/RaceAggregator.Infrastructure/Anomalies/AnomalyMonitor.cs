using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RaceAggregator.Application.Anomalies;
using RaceAggregator.Application.Statistics;

namespace RaceAggregator.Infrastructure.Anomalies;

public sealed class AnomalyMonitorOptions
{
    public const string SectionName = "AnomalyDetection";

    [Range(1, 3600)]
    public int IntervalSeconds { get; set; } = 60;

    [Range(1, 60)]
    public int WindowMinutes { get; set; } = 5;

    [Range(1.0, double.MaxValue, MinimumIsExclusive = true)]
    public double Threshold { get; set; } = 1.5;

    [Range(1, int.MaxValue)]
    public int MinRecentRequests { get; set; } = 5;

    [Range(1, int.MaxValue)]
    public int MinBaselineRequests { get; set; } = 20;
}

public sealed partial class AnomalyMonitor(
    IRequestStatisticsStore store,
    AnomalySettings settings,
    TimeProvider time,
    IOptions<AnomalyMonitorOptions> options,
    ILogger<AnomalyMonitor> logger) : BackgroundService
{
    private PeriodicTimer? _timer;

    // The timer is created here, not in ExecuteAsync: the host runs ExecuteAsync on a background thread, so a timer made
    // there can miss a test's first Advance.
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.IntervalSeconds), time);
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await _timer!.WaitForNextTickAsync(stoppingToken))
            {
                EvaluateOnce();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        _timer?.Dispose();
    }

    public override void Dispose()
    {
        _timer?.Dispose();
        base.Dispose();
    }

    public void EvaluateOnce()
    {
        try
        {
            foreach (var api in store.GetSnapshot().Apis)
            {
                if (AnomalyRule.Evaluate(api, settings) is { } anomaly)
                {
                    LogAnomaly(anomaly.Api, anomaly.RecentAvgMs, anomaly.RecentCount, anomaly.BaselineAvgMs, anomaly.BaselineCount, anomaly.Ratio);
                }
            }
        }
        catch (Exception exception)
        {
            LogEvaluationFailed(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message =
        "Latency anomaly for {Api}: recent average {RecentAvgMs} ms over {RecentCount} requests vs baseline {BaselineAvgMs} ms over {BaselineCount} requests (ratio {Ratio})")]
    private partial void LogAnomaly(string api, double recentAvgMs, long recentCount, double baselineAvgMs, long baselineCount, double ratio);

    [LoggerMessage(Level = LogLevel.Error, Message = "Anomaly evaluation failed")]
    private partial void LogEvaluationFailed(Exception exception);
}
