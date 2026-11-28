using System.IO.Pipelines;
using System.Net;
using System.Text;

namespace RaceAggregator.Infrastructure.UnitTests.TestDoubles;

/// <summary>
/// Answers requests from routes (matched on the path and query) or from a queue that serves any request.
/// An outcome is an <see cref="HttpStatusCode"/>, an <see cref="Exception"/>, a (status, sample file) tuple,
/// a <c>Func&lt;HttpResponseMessage&gt;</c> for responses that need headers, or a <see cref="Pipe"/>:
/// a 200 whose body ends only when the test completes the pipe's writer.
/// </summary>
public sealed class ScriptedHandler : HttpMessageHandler
{
    private readonly List<(string Prefix, object Outcome)> _routes = [];
    private readonly Queue<object> _queue = new();

    public int Calls => Requests.Count;

    public List<HttpRequestMessage> Requests { get; } = [];

    public ScriptedHandler Route(string prefix, object outcome)
    {
        _routes.Add((prefix, outcome));
        return this;
    }

    public ScriptedHandler Enqueue(object outcome)
    {
        _queue.Enqueue(outcome);
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        cancellationToken.ThrowIfCancellationRequested();

        var path = request.RequestUri!.PathAndQuery;
        var route = _routes.FirstOrDefault(r => path.Contains("/" + r.Prefix, StringComparison.Ordinal));
        object outcome;
        if (route.Prefix is not null)
        {
            outcome = route.Outcome;
        }
        else if (!_queue.TryDequeue(out outcome!))
        {
            throw new InvalidOperationException($"No scripted outcome for {path}");
        }

        return Task.FromResult(Respond(outcome));
    }

    private static HttpResponseMessage Respond(object outcome) => outcome switch
    {
        HttpStatusCode status => new HttpResponseMessage(status),
        Exception exception => throw exception,
        (HttpStatusCode status, string sample) => new HttpResponseMessage(status)
        {
            Content = new StringContent(SampleFiles.Read(sample), Encoding.UTF8, "application/json"),
        },
        Func<HttpResponseMessage> factory => factory(),
        Pipe body => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body.Reader.AsStream()) },
        _ => throw new InvalidOperationException($"Unsupported outcome {outcome.GetType()}"),
    };
}
