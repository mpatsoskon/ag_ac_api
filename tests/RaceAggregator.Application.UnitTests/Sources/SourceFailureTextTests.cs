using RaceAggregator.Application.Sources;

namespace RaceAggregator.Application.UnitTests.Sources;

public class SourceFailureTextTests
{
    [Theory]
    [InlineData(SourceFailure.LiveSessionLockout, "live session lockout")]
    [InlineData(SourceFailure.RateLimited, "rate limited")]
    [InlineData(SourceFailure.Timeout, "timeout")]
    [InlineData(SourceFailure.CircuitOpen, "circuit open")]
    [InlineData(SourceFailure.ProviderError, "provider error")]
    public void Describe_matches_the_spec_wording(SourceFailure failure, string expected) =>
        SourceFailureText.Describe(failure).ShouldBe(expected);
}
