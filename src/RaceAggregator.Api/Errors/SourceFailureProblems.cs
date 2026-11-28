using System.Globalization;
using RaceAggregator.Application.Sources;

namespace RaceAggregator.Api.Errors;

public static class SourceFailureProblems
{
    private static readonly TimeSpan DefaultRetryAfter = TimeSpan.FromSeconds(60);

    /// <summary>503 naming each provider's failure, with <c>Retry-After</c> when a provider was rate limited.</summary>
    public static IResult ForResults(ResultsUnavailableException failure)
    {
        var problem = TypedResults.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Race results unavailable",
            detail: failure.Describe());
        return failure.Failures.Any(f => f.Failure == SourceFailure.RateLimited)
            ? new RetryAfterResult(problem, failure.RetryAfter ?? DefaultRetryAfter)
            : problem;
    }

    private sealed class RetryAfterResult(IResult problem, TimeSpan retryAfter) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return problem.ExecuteAsync(httpContext);
        }
    }
}
