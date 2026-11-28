namespace RaceAggregator.Api.Contracts;

/// <summary>Credentials of a demo user.</summary>
public sealed record TokenRequest(string? Username, string? Password);

/// <summary>A signed bearer token and the moment it expires.</summary>
public sealed record TokenResponse(string AccessToken, string TokenType, DateTime ExpiresAt);
