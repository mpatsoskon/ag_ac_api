using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using RaceAggregator.Application.Races;

namespace RaceAggregator.Api.OpenApi;

/// <summary>
/// Lists the allowed values of the string parameters that the handler validates, marks the season as required, and
/// types the numeric ones as plain integers; ASP.NET Core describes a number as <c>["integer","string"]</c> with a pattern.
/// </summary>
public sealed class QueryParameterTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        foreach (var parameter in operation.Parameters ?? [])
        {
            if (parameter.In is not (ParameterLocation.Query or ParameterLocation.Path) || parameter.Schema is not OpenApiSchema schema)
            {
                continue;
            }

            switch (parameter.Name)
            {
                case "conditions":
                    schema.Enum = [JsonValue.Create("wet"), JsonValue.Create("dry")];
                    break;
                case "sort":
                    schema.Enum =
                    [
                        .. RacesRequestParser.SortNames
                            .SelectMany(name => new[] { name, "-" + name })
                            .Select(value => (JsonNode)JsonValue.Create(value)),
                    ];
                    break;
                case "season" or "round" or "page" or "pageSize":
                    schema.Type = JsonSchemaType.Integer;
                    schema.Pattern = null;
                    break;
            }

            // The contract keeps season nullable so that the parser reports a missing one with the other errors.
            if (parameter is OpenApiParameter { Name: "season" } season)
            {
                season.Required = true;
            }
        }

        return Task.CompletedTask;
    }
}
