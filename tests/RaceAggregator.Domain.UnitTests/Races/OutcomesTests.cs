using RaceAggregator.Domain.Races;

namespace RaceAggregator.Domain.UnitTests.Races;

public class OutcomesTests
{
    [Theory]
    [InlineData("1",  "Finished",      58, Outcome.Finished)]
    [InlineData("12", "Lapped",        57, Outcome.Finished)]
    [InlineData("14", "+2 Laps",       56, Outcome.Finished)]
    [InlineData("D",  "Disqualified",  56, Outcome.Disqualified)]
    [InlineData("19", "Disqualified",  56, Outcome.Disqualified)]   // Hamilton, Austin 2023
    [InlineData("W",  "Did not start",  0, Outcome.DidNotStart)]
    [InlineData("W",  "Engine",         0, Outcome.DidNotStart)]    // Vettel, Bahrain 2016
    [InlineData("W",  "Withdrew",      47, Outcome.Retired)]        // Alonso, Mexico City 2023
    [InlineData("17", "Withdrew",      55, Outcome.Retired)]        // Magnussen, Turkey 2020: classified retiree
    [InlineData("R",  "+9 Laps",       49, Outcome.Retired)]        // di Grassi, Brazil 2010: not classified
    [InlineData("R",  "Accident",       0, Outcome.Retired)]
    [InlineData("18", "Retired",       52, Outcome.Retired)]
    public void Jolpica_outcomes_follow_the_ordered_rule(string positionText, string status, int laps, Outcome expected) =>
        Outcomes.FromJolpica(positionText, status, laps).ShouldBe(expected);

    [Fact]
    public void Disqualified_drivers_lose_their_position() =>
        Outcomes.JolpicaPosition("19", Outcome.Disqualified).ShouldBeNull();

    [Theory]
    [InlineData("12", Outcome.Finished, 12)]
    [InlineData("R", Outcome.Retired, null)]
    public void Position_is_the_numeric_position_text(string positionText, Outcome outcome, int? expected) =>
        Outcomes.JolpicaPosition(positionText, outcome).ShouldBe(expected);

    [Theory]
    [InlineData(true, false, false, 3, Outcome.Disqualified)]
    [InlineData(false, true, false, null, Outcome.DidNotStart)]
    [InlineData(false, false, true, null, Outcome.Retired)]
    [InlineData(false, false, false, null, Outcome.Disqualified)]  // Austin 2023: unflagged DSQ
    [InlineData(false, false, false, 1, Outcome.Finished)]
    public void OpenF1_outcomes_follow_the_flags(bool dsq, bool dns, bool dnf, int? position, Outcome expected) =>
        Outcomes.FromOpenF1(dsq, dns, dnf, position).ShouldBe(expected);
}
