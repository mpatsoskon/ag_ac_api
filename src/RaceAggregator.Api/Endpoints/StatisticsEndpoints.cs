using Microsoft.Extensions.Options;
using RaceAggregator.Api.Contracts;
using RaceAggregator.Application.Statistics;
using RaceAggregator.Infrastructure.Statistics;

namespace RaceAggregator.Api.Endpoints;

public static class StatisticsEndpoints
{
    public static IEndpointRouteBuilder MapStatisticsEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/statistics", GetStatistics)
            .RequireAuthorization("admin")
            .WithName("GetStatistics")
            .WithSummary("Request statistics per external API")
            .WithDescription("Request counts and response times per external API since the service started, in performance buckets. Needs the admin role.")
            .Produces<StatisticsResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return routes;
    }

    private static IResult GetStatistics(IRequestStatisticsStore store, IOptions<RequestStatisticsOptions> options)
    {
        var thresholds = new BucketThresholds(options.Value.FastBelowMs, options.Value.SlowAboveMs);
        return TypedResults.Ok(StatisticsResponse.From(store.GetSnapshot(), thresholds));
    }
}
