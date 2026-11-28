using RaceAggregator.Api.Contracts;
using RaceAggregator.Infrastructure.Auth;

namespace RaceAggregator.Api.Endpoints;

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "token";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/api/auth/token", IssueToken)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicy)
            .WithName("IssueToken")
            .WithSummary("Issue a bearer token")
            .WithDescription("Exchanges demo-user credentials for a signed JWT. Limited per client IP.")
            .Produces<TokenResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        return routes;
    }

    private static IResult IssueToken(TokenRequest request, DemoUserAuthenticator authenticator, TokenIssuer issuer)
    {
        var user = authenticator.Authenticate(request.Username ?? "", request.Password ?? "");
        if (user is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Invalid credentials",
                detail: "The username or password is wrong.");
        }

        var token = issuer.Issue(user);
        return Results.Ok(new TokenResponse(
            token.AccessToken,
            "Bearer",
            DateTime.UnixEpoch.AddSeconds(token.ExpiresAt.ToUnixTimeSeconds())));
    }
}
