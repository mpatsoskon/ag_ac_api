using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RaceAggregator.Api.IntegrationTests.TestDoubles;

/// <summary>
/// The network for the app under test: answers each request with a recorded response from <c>Samples/{folder}</c>,
/// named by <see cref="FileName"/>. An unknown request gets 404 <c>{"missing":"&lt;file name&gt;"}</c>, and the name
/// and URL go to the output of the test that created the handler, so the sample can be fetched and added.
/// </summary>
public sealed partial class SampleHandler : HttpMessageHandler
{
    private const int MaxNameLength = 120;

    private readonly string? _folder;
    private readonly ITestOutputHelper? _output = TestContext.Current.TestOutputHelper;
    private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _failedHosts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _callsByHost = new(StringComparer.OrdinalIgnoreCase);
    private readonly TaskCompletionSource _requested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _calls;

    /// <param name="folder">A folder under the test output's <c>Samples</c>; without one, every request is missing.</param>
    public SampleHandler(string? folder = null)
    {
        _folder = folder is null ? null : Path.Combine(AppContext.BaseDirectory, "Samples", folder);
    }

    public int Calls => Volatile.Read(ref _calls);

    public int CallsTo(string host) => _callsByHost.GetValueOrDefault(host);

    /// <summary>Completes when the first request arrives.</summary>
    public Task Requested => _requested.Task;

    /// <summary>Every response waits for this task, so a test can act while an upstream call is in flight.</summary>
    public Task Hold { get; init; } = Task.CompletedTask;

    /// <summary>Answers every request to <paramref name="host"/> with <paramref name="respond"/> instead of a sample.</summary>
    public void FailHost(string host, Func<HttpResponseMessage> respond) => _failedHosts[host] = respond;

    /// <summary>
    /// The host, path and sorted query, with every character outside <c>[A-Za-z0-9.-]</c> replaced by <c>_</c>.
    /// Names longer than 120 characters keep their first 80 and add <c>_</c> and 16 hex characters of SHA-256.
    /// </summary>
    public static string FileName(Uri uri)
    {
        var query = string.Join('&', uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Order(StringComparer.Ordinal));
        var name = Unsafe().Replace($"{uri.Host}{uri.AbsolutePath}{(query.Length == 0 ? "" : "?" + query)}", "_");
        if (name.Length <= MaxNameLength)
        {
            return name;
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        return $"{name[..80]}_{hash[..16]}";
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        _callsByHost.AddOrUpdate(request.RequestUri!.Host, 1, (_, calls) => calls + 1);
        _requested.TrySetResult();
        await Hold.WaitAsync(cancellationToken);

        var uri = request.RequestUri!;
        if (_failedHosts.TryGetValue(uri.Host, out var respond))
        {
            return respond();
        }

        var name = FileName(uri);
        var path = _folder is null ? null : Path.Combine(_folder, name);
        if (path is null || !File.Exists(path))
        {
            _output?.WriteLine($"SampleHandler: missing {name} for {request.Method} {uri}");
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = JsonContent.Create(new { missing = name }) };
        }

        // Read whole on each request, so no file handle outlives it and a disposed handler holds nothing open.
        var content = new ByteArrayContent(await File.ReadAllBytesAsync(path, cancellationToken));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    [GeneratedRegex("[^A-Za-z0-9.-]")]
    private static partial Regex Unsafe();
}
