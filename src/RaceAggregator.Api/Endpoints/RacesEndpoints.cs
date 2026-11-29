using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using RaceAggregator.Api.Contracts;
using RaceAggregator.Api.Errors;
using RaceAggregator.Application.RaceDetails;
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
        routes.MapGet("/api/races/{season}/{round}", GetRaceDetails)
            .WithName("GetRaceDetails")
            .WithSummary("One race in full")
            .WithDescription("A race of a completed season with its classification, race-control events and hourly weather.")
            .Produces<RaceDetailsResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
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

    private static async Task<IResult> GetRaceDetails(
        [Description("A completed season, from Seasons:Min (2007) to last year.")] int season,
        [Description("The race's round number, 1 to 30: the same value as items[].round in the list.")] int round,
        GetRaceDetailsHandler handler,
        CancellationToken ct) =>
        await handler.HandleAsync(season, round, ct) switch
        {
            GetRaceDetailsResult.Ok ok => TypedResults.Ok(RaceDetailsResponse.From(ok)),
            GetRaceDetailsResult.Invalid invalid => TypedResults.ValidationProblem(invalid.Errors),
            GetRaceDetailsResult.NotFound missing => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Race not found",
                detail: string.Create(CultureInfo.InvariantCulture, $"Season {missing.Season} has no round {missing.Round}.")),
            GetRaceDetailsResult.ResultsFailed failed => SourceFailureProblems.ForResults(failed.Failure),
            var other => throw new UnreachableException($"GET /api/races/{{season}}/{{round}} has no response for {other.GetType().Name}."),
        };
}
