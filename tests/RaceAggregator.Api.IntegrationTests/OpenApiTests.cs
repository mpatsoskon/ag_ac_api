using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace RaceAggregator.Api.IntegrationTests;

public class OpenApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly HashSet<string> Methods = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    private Task<JsonElement> DocumentAsync() =>
        factory.CreateClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json", TestContext.Current.CancellationToken);

    private static List<(string Name, JsonElement Operation)> Operations(JsonElement document) =>
    [
        .. from path in document.GetProperty("paths").EnumerateObject()
           from operation in path.Value.EnumerateObject()
           where Methods.Contains(operation.Name)
           select ($"{operation.Name.ToUpperInvariant()} {path.Name}", operation.Value),
    ];

    // An operation without a security list of its own falls under the document's.
    private static string[] SecuritySchemes(JsonElement document, string path, string method)
    {
        var operation = document.GetProperty("paths").GetProperty(path).GetProperty(method);
        if (!operation.TryGetProperty("security", out var requirements) && !document.TryGetProperty("security", out requirements))
        {
            return [];
        }

        return [.. requirements.EnumerateArray().SelectMany(requirement => requirement.EnumerateObject()).Select(scheme => scheme.Name)];
    }

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) ? value.GetString() : null;

    [Fact]
    public async Task OpenApi_document_is_served_anonymously()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_the_token_operation_is_anonymous()
    {
        var document = await DocumentAsync();

        SecuritySchemes(document, "/api/auth/token", "post").ShouldBeEmpty();
        SecuritySchemes(document, "/api/races", "get").ShouldBe(["Bearer"]);
        SecuritySchemes(document, "/api/races/{season}/{round}", "get").ShouldBe(["Bearer"]);
        SecuritySchemes(document, "/api/statistics", "get").ShouldBe(["Bearer"]);
    }

    [Fact]
    public async Task Every_operation_and_parameter_is_described()
    {
        var operations = Operations(await DocumentAsync());

        operations.ShouldNotBeEmpty();
        foreach (var (name, operation) in operations)
        {
            Text(operation, "summary").ShouldNotBeNullOrWhiteSpace($"{name} has no summary");
            Text(operation, "description").ShouldNotBeNullOrWhiteSpace($"{name} has no description");
            var parameters = operation.TryGetProperty("parameters", out var list) ? list.EnumerateArray().ToList() : [];
            foreach (var parameter in parameters)
            {
                Text(parameter, "description").ShouldNotBeNullOrWhiteSpace($"{name} has no description for {Text(parameter, "name")}");
            }
        }
    }
}
