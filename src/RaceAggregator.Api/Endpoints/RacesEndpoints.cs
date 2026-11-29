using System.Diagnostics;
using RaceAggregator.Api.Contracts;
using RaceAggregator.Api.Errors;
using RaceAggregator.Application.Races;

namespace RaceAggregator.Api.Endpoints;

public static class RacesEndpoints
{
    public static IEndpointRouteBuilder MapRacesEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/races", GetRaces)
            .WithName("GetRaces")
            .WithSummary("List a season's races")
            .WithDescription("The Grand Prix races of one completed season with their results, filtered, sorted and paged.")
            .Produces<RacesResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        return routes;
    }

    private static async Task<IResult> GetRaces(
        [AsParameters] RacesQueryParameters parameters, GetRacesHandler handler, CancellationToken ct) =>
        await handler.HandleAsync(parameters.ToQuery(), ct) switch
        {
            GetRacesResult.Ok ok => TypedResults.Ok(RacesResponse.From(ok)),
            GetRacesResult.Invalid invalid => TypedResults.ValidationProblem(invalid.Errors),
            GetRacesResult.ResultsFailed failed => SourceFailureProblems.ForResults(failed.Failure),
            GetRacesResult.SearchFailed failed => SourceFailureProblems.ForSearch(failed.Failure),
            var other => throw new UnreachableException($"GET /api/races has no response for {other.GetType().Name}."),
        };
}
