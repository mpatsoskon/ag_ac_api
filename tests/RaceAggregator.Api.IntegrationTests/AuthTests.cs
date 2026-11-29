using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.Auth;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Demo_credentials_get_a_bearer_token()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/token", new { username = "demo", password = "demo-pass" }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("tokenType").GetString().ShouldBe("Bearer");
        body.GetProperty("accessToken").GetString().ShouldNotBeNullOrEmpty();
        body.GetProperty("expiresAt").GetDateTime().ShouldBeGreaterThan(DateTime.UtcNow);
    }

    [Fact]
    public async Task Bad_credentials_get_401_problem_details()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/token", new { username = "demo", password = "wrong" }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task Malformed_body_gets_400_in_development()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/auth/token", Json("{not json"), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task Unknown_route_without_token_gets_401_problem_details()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/nothing-here", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Issued_token_is_accepted_by_the_bearer_handler()
    {
        var client = await factory.CreateClientAs("demo");

        var response = await client.GetAsync("/api/nothing-here", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Production_401_has_a_problem_details_body_with_trace_id()
    {
        await using var production = factory.WithEnvironment("Production");
        var client = production.CreateClient();

        var response = await client.GetAsync("/api/nothing-here", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void Production_host_with_a_short_signing_key_fails_to_start()
    {
        using var production = factory
            .WithEnvironment("Production")
            .WithSettings(new Dictionary<string, string?> { ["Jwt:SigningKey"] = "too-short" });

        Should.Throw<Exception>(() => production.CreateClient());
    }

    [Fact]
    public void Development_host_with_a_short_signing_key_fails_to_start()
    {
        using var development = factory
            .WithEnvironment("Development")
            .WithSettings(new Dictionary<string, string?> { ["Jwt:SigningKey"] = "too-short" });

        Should.Throw<Exception>(() => development.CreateClient());
    }

    [Fact]
    public async Task Development_host_without_a_signing_key_starts_and_issues_tokens()
    {
        await using var development = factory
            .WithEnvironment("Development")
            .WithSettings(new Dictionary<string, string?> { ["Jwt:SigningKey"] = "" });
        var client = development.CreateClient();
        development.Services.GetRequiredService<IOptions<JwtOptions>>().Value.SigningKey.ShouldBeEmpty();

        var response = await client.PostAsJsonAsync("/api/auth/token", new { username = "demo", password = "demo-pass" }, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        client.DefaultRequestHeaders.Authorization = new("Bearer", body.GetProperty("accessToken").GetString());
        (await client.GetAsync("/api/nothing-here", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public void Demo_user_without_a_role_fails_to_start()
    {
        using var broken = factory.WithSettings(new Dictionary<string, string?> { ["Auth:Users:0:Role"] = "" });

        Should.Throw<Exception>(() => broken.CreateClient());
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar/v1")]
    public async Task OpenApi_and_Scalar_stay_anonymous(string path)
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Eleventh_token_request_in_a_minute_gets_429()
    {
        await using var limited = factory.WithSettings(new Dictionary<string, string?> { ["TokenEndpoint:PermitsPerMinute"] = "10" });
        var client = limited.CreateClient();

        HttpResponseMessage? last = null;
        for (var i = 0; i < 11; i++)
        {
            last = await client.PostAsJsonAsync("/api/auth/token", new { username = "demo", password = "wrong" }, TestContext.Current.CancellationToken);
        }

        last!.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        last.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }
}
