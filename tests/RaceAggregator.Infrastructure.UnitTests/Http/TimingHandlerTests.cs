using System.IO.Pipelines;
using System.Net;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.Http;

public class TimingHandlerTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly IRequestStatisticsStore _store = Substitute.For<IRequestStatisticsStore>();

    [Fact]
    public async Task Duration_includes_reading_the_body()
    {
        var body = new Pipe();
        using var invoker = Invoker(new ScriptedHandler().Enqueue(body));

        var sending = invoker.SendAsync(Request(), TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromMilliseconds(150));
        await body.Writer.CompleteAsync();
        using var response = await sending;

        _store.Received(1).Record(ApiNames.Jolpica, TimeSpan.FromMilliseconds(150), false);
    }

    [Fact]
    public async Task Non_success_is_recorded_as_failed()
    {
        using var invoker = Invoker(new ScriptedHandler().Enqueue(HttpStatusCode.ServiceUnavailable));

        using var response = await invoker.SendAsync(Request(), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        _store.Received(1).Record(ApiNames.Jolpica, Arg.Any<TimeSpan>(), true);
    }

    [Fact]
    public async Task Cancelled_attempt_is_recorded_as_failed_and_rethrown()
    {
        var body = new Pipe();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var invoker = Invoker(new ScriptedHandler().Enqueue(body));

        var sending = invoker.SendAsync(Request(), cancel.Token);
        _time.Advance(TimeSpan.FromMilliseconds(50));
        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => sending);
        _store.Received(1).Record(ApiNames.Jolpica, TimeSpan.FromMilliseconds(50), true);
    }

    private HttpMessageInvoker Invoker(HttpMessageHandler inner) =>
        new(new TimingHandler(ApiNames.Jolpica, _store, _time) { InnerHandler = inner });

    private static HttpRequestMessage Request() => new(HttpMethod.Get, "https://example.test/x");
}
