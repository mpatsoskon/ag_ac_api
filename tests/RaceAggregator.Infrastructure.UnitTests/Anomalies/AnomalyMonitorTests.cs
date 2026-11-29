using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using RaceAggregator.Application.Anomalies;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Anomalies;

namespace RaceAggregator.Infrastructure.UnitTests.Anomalies;

public sealed class AnomalyMonitorTests
{
    private sealed class StubStore(Func<RequestStatisticsSnapshot> snapshot) : IRequestStatisticsStore
    {
        public void Register(string api) { }

        public void Record(string api, TimeSpan duration, bool failed) { }

        public RequestStatisticsSnapshot GetSnapshot() => snapshot();
    }

    private static RequestStatisticsSnapshot Snapshot(WindowStatistics recent, WindowStatistics baseline)
    {
        var none = new BucketStatistics(0, null);
        return new RequestStatisticsSnapshot(DateTimeOffset.UnixEpoch,
            [new ApiStatistics("open-meteo", 25, 0, null, none, none, none, recent, baseline)]);
    }

    private static (AnomalyMonitor Monitor, FakeLogger<AnomalyMonitor> Logger, FakeTimeProvider Time) Create(Func<RequestStatisticsSnapshot> snapshot)
    {
        var logger = new FakeLogger<AnomalyMonitor>();
        var time = new FakeTimeProvider();
        var monitor = new AnomalyMonitor(new StubStore(snapshot), new AnomalySettings(), time,
            Options.Create(new AnomalyMonitorOptions { IntervalSeconds = 60 }), logger);
        return (monitor, logger, time);
    }

    [Fact]
    public void Monitor_logs_one_warning_per_anomalous_api()
    {
        var (monitor, logger, _) = Create(() => Snapshot(new(5, 300), new(20, 100)));

        monitor.EvaluateOnce();

        var record = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.StructuredState.ShouldNotBeNull();
        record.StructuredState.ShouldContain(new KeyValuePair<string, string?>("Api", "open-meteo"));
        record.StructuredState.ShouldContain(new KeyValuePair<string, string?>("Ratio", "3"));
    }

    [Fact]
    public void Monitor_survives_a_failing_evaluation()
    {
        var (monitor, logger, _) = Create(() => throw new InvalidOperationException("store is broken"));

        Should.NotThrow(monitor.EvaluateOnce);

        var record = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Error);
        record.Exception.ShouldBeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task Timer_ticks_with_fake_time()
    {
        var (monitor, logger, time) = Create(() => Snapshot(new(5, 300), new(20, 100)));

        await monitor.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            time.Advance(TimeSpan.FromSeconds(60));

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (logger.Collector.Count == 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            logger.Collector.GetSnapshot().ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
        }
        finally
        {
            await monitor.StopAsync(TestContext.Current.CancellationToken);
        }
    }
}
