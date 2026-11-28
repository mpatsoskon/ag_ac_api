using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using RaceAggregator.Infrastructure.Http;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class StatisticsEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Statistics_needs_the_admin_role()
    {
        var demo = await factory.CreateClientAs("demo");
        var admin = await factory.CreateClientAs("admin");

        var forbidden = await demo.GetAsync("/api/statistics", TestContext.Current.CancellationToken);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        forbidden.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await forbidden.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("status").GetInt32().ShouldBe(403);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
        (await admin.GetAsync("/api/statistics", TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Statistics_lists_every_registered_api_with_zero_requests()
    {
        var registered = factory.Services.GetServices<ExternalApiName>().Select(api => api.Value).ToList();
        var admin = await factory.CreateClientAs("admin");

        var response = await admin.GetAsync("/api/statistics", TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var apis = json.RootElement.GetProperty("apis").EnumerateArray().ToList();
        apis.Select(api => api.GetProperty("name").GetString()).ShouldBe(registered, ignoreOrder: true);
        foreach (var api in apis)
        {
            api.GetProperty("totalRequests").GetInt64().ShouldBe(0);
            api.GetProperty("failedRequests").GetInt64().ShouldBe(0);
            api.GetProperty("averageResponseTimeMs").ValueKind.ShouldBe(JsonValueKind.Null);
            foreach (var bucket in new[] { "fast", "average", "slow" })
            {
                var entry = api.GetProperty("buckets").GetProperty(bucket);
                entry.GetProperty("requests").GetInt64().ShouldBe(0);
                entry.GetProperty("averageResponseTimeMs").ValueKind.ShouldBe(JsonValueKind.Null);
            }
        }

        var first = apis[0].GetProperty("buckets");
        first.GetProperty("fast").GetProperty("range").GetString().ShouldBe("< 100 ms");
        first.GetProperty("average").GetProperty("range").GetString().ShouldBe("100–200 ms");
        first.GetProperty("slow").GetProperty("range").GetString().ShouldBe("> 200 ms");
    }
}
