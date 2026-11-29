using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.Http;

public class FaultInjectionHandlerTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeLogger<FaultInjectionHandler> _logger = new();
    private readonly SwitchMonitor _switch = new();

    [Fact]
    public async Task Latency_delays_only_the_chosen_api()
    {
        _switch.Current = new FaultInjectionOptions { Enabled = true, Api = ApiNames.OpenMeteo, Mode = FaultMode.Latency, DelayMs = 400 };
        var inner = new ScriptedHandler().Enqueue(HttpStatusCode.OK).Enqueue(HttpStatusCode.OK);

        var other = Invoker(ApiNames.Jolpica, inner).SendAsync(Request(), TestContext.Current.CancellationToken);
        using var otherResponse = await other;
        var chosen = Invoker(ApiNames.OpenMeteo, inner).SendAsync(Request(), TestContext.Current.CancellationToken);

        chosen.IsCompleted.ShouldBeFalse();
        _time.Advance(TimeSpan.FromMilliseconds(399));
        chosen.IsCompleted.ShouldBeFalse();
        _time.Advance(TimeSpan.FromMilliseconds(1));
        using var response = await chosen;
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        inner.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task Outage_returns_503_without_sending()
    {
        _switch.Current = new FaultInjectionOptions { Enabled = true, Api = ApiNames.Jolpica, Mode = FaultMode.Outage };
        var inner = new ScriptedHandler();

        using var response = await Invoker(ApiNames.Jolpica, inner).SendAsync(Request(), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        inner.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Switch_change_applies_without_restart()
    {
        var inner = new ScriptedHandler().Enqueue(HttpStatusCode.OK).Enqueue(HttpStatusCode.OK);
        var invoker = Invoker(ApiNames.Jolpica, inner);

        _switch.Current = new FaultInjectionOptions { Enabled = false, Api = ApiNames.Jolpica, Mode = FaultMode.Outage };
        using var before = await invoker.SendAsync(Request(), TestContext.Current.CancellationToken);
        _switch.Current = new FaultInjectionOptions { Enabled = true, Api = ApiNames.Jolpica, Mode = FaultMode.Outage };
        using var during = await invoker.SendAsync(Request(), TestContext.Current.CancellationToken);
        _switch.Current = new FaultInjectionOptions { Enabled = false, Api = ApiNames.Jolpica, Mode = FaultMode.Outage };
        using var after = await invoker.SendAsync(Request(), TestContext.Current.CancellationToken);

        before.StatusCode.ShouldBe(HttpStatusCode.OK);
        during.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        after.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Bad_enum_value_is_treated_as_off()
    {
        _switch.Failure = new InvalidOperationException("Failed to convert configuration value 'lateny' to type 'FaultMode'.");
        var inner = new ScriptedHandler().Enqueue(HttpStatusCode.OK).Enqueue(HttpStatusCode.OK);
        var invoker = Invoker(ApiNames.Jolpica, inner);

        using var first = await invoker.SendAsync(Request(), TestContext.Current.CancellationToken);
        using var second = await invoker.SendAsync(Request(), TestContext.Current.CancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        _logger.Collector.GetSnapshot().Count(record => record.Level == LogLevel.Warning).ShouldBe(1);
    }

    private HttpMessageInvoker Invoker(string api, HttpMessageHandler inner) =>
        new(new FaultInjectionHandler(api, _switch, _time, _logger) { InnerHandler = inner });

    private static HttpRequestMessage Request() => new(HttpMethod.Get, "https://example.test/x");

    private sealed class SwitchMonitor : IOptionsMonitor<FaultInjectionOptions>
    {
        public FaultInjectionOptions Current { get; set; } = new();

        public Exception? Failure { get; set; }

        public FaultInjectionOptions CurrentValue => Failure is null ? Current : throw Failure;

        public FaultInjectionOptions Get(string? name) => CurrentValue;

        public IDisposable? OnChange(Action<FaultInjectionOptions, string?> listener) => null;
    }
}
