using System.Collections.Immutable;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RaceAggregator.Application.Ports;
using RaceAggregator.Application.Sources;
using RaceAggregator.Domain.Races;

namespace RaceAggregator.Application.UnitTests.Sources;

public class FallbackRaceResultsTests
{
    private static readonly FallbackSettings Settings = new("jolpica", "Jolpica", "openf1", "OpenF1", 2023);

    private readonly IRaceResultsSource _primary = Substitute.For<IRaceResultsSource>();
    private readonly IRaceResultsSource _fallback = Substitute.For<IRaceResultsSource>();
    private readonly FallbackRaceResults _sut;

    public FallbackRaceResultsTests() => _sut = new FallbackRaceResults(_primary, _fallback, Settings);

    private static Season SeasonWithOneRace(int year) =>
        new(year, [new Race(year, 1, "Test GP", DateTimeOffset.UnixEpoch, null,
            new Circuit("Circuit", "Town", "Country", null), "2024 Test Grand Prix", [])]);

    private static SourceUnavailableException Failure(string provider, SourceFailure failure) => new(provider, failure);

    [Fact]
    public async Task Primary_success_is_marked_primary()
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(SeasonWithOneRace(2024));

        var result = await _sut.GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        result.Origin.ShouldBe(DataOrigin.Primary);
        result.Provider.ShouldBe("jolpica");
        result.PrimaryFailure.ShouldBeNull();
        _fallback.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Primary_failure_falls_back_for_2023_on()
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).ThrowsAsync(Failure("jolpica", SourceFailure.ProviderError));
        _fallback.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(SeasonWithOneRace(2024));

        var result = await _sut.GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        result.Origin.ShouldBe(DataOrigin.Fallback);
        result.Provider.ShouldBe("openf1");
        result.PrimaryFailure.ShouldNotBeNull().Failure.ShouldBe(SourceFailure.ProviderError);
    }

    [Fact]
    public async Task Empty_primary_season_falls_back()
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(new Season(2024, []));
        _fallback.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(SeasonWithOneRace(2024));

        var result = await _sut.GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        result.Origin.ShouldBe(DataOrigin.Fallback);
        var failure = result.PrimaryFailure.ShouldNotBeNull();
        failure.Failure.ShouldBe(SourceFailure.ProviderError);
        failure.Detail.ShouldBe("empty season");
    }

    [Fact]
    public async Task Season_before_the_fallback_rethrows_the_primary_failure()
    {
        _primary.GetSeasonAsync(2010, Arg.Any<CancellationToken>()).ThrowsAsync(Failure("jolpica", SourceFailure.Timeout));

        var ex = await Should.ThrowAsync<ResultsUnavailableException>(
            () => _sut.GetSeasonAsync(2010, TestContext.Current.CancellationToken));

        ex.Failures.Count.ShouldBe(1);
        ex.Failures[0].Failure.ShouldBe(SourceFailure.Timeout);
        _fallback.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Both_failing_describes_both()
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).ThrowsAsync(Failure("jolpica", SourceFailure.ProviderError));
        _fallback.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).ThrowsAsync(
            new SourceUnavailableException("openf1", SourceFailure.LiveSessionLockout, retryAfter: TimeSpan.FromMinutes(5)));

        var ex = await Should.ThrowAsync<ResultsUnavailableException>(
            () => _sut.GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        ex.Describe().ShouldBe("Jolpica: provider error; OpenF1 (fallback): live session lockout");
        ex.Failures.Count.ShouldBe(2);
        ex.RetryAfter.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Primary_recovery_wins_again()
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<Season>(Failure("jolpica", SourceFailure.ProviderError)),
                     _ => Task.FromResult(SeasonWithOneRace(2024)));
        _fallback.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).Returns(SeasonWithOneRace(2024));

        var first = await _sut.GetSeasonAsync(2024, TestContext.Current.CancellationToken);
        var second = await _sut.GetSeasonAsync(2024, TestContext.Current.CancellationToken);

        first.Origin.ShouldBe(DataOrigin.Fallback);
        second.Origin.ShouldBe(DataOrigin.Primary);
        second.PrimaryFailure.ShouldBeNull();
    }

    [Fact]
    public async Task Cancellation_never_falls_back()
    {
        _primary.GetSeasonAsync(2024, Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(
            () => _sut.GetSeasonAsync(2024, TestContext.Current.CancellationToken));

        _fallback.ReceivedCalls().ShouldBeEmpty();
    }
}
