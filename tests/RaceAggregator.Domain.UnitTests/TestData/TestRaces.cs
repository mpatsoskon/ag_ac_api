using System.Collections.Immutable;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Track;

namespace RaceAggregator.Domain.UnitTests.TestData;

internal static class TestRaces
{
    public static RaceResult Result(
        string code,
        int? position,
        int? grid,
        Outcome outcome = Outcome.Finished,
        string team = "Team",
        string? status = null,
        int laps = 60) =>
        new(new Driver(code.ToLowerInvariant(), code, code), team, position,
            position?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "R",
            grid, outcome, status, laps);

    public static Race Race(params RaceResult[] results) =>
        new(2024, 1, "Test Grand Prix", new DateTimeOffset(2024, 1, 1, 14, 0, 0, TimeSpan.Zero), null,
            new Circuit("Test Circuit", "Town", "Country", null), "2024 Test Grand Prix", [.. results]);

    // VER wins from grid 17 (+16), NOR drops from pole to P6; two retirements and one non-starter.
    public static Race SaoPaulo2024()
    {
        var results = new List<RaceResult>
        {
            Result("VER", 1, 17),
            Result("OCO", 2, 2),
            Result("GAS", 3, 3),
            Result("RUS", 4, 4),
            Result("LEC", 5, 5),
            Result("NOR", 6, 1),
        };
        string[] rest = ["ALB", "SAI", "HAM", "PIA", "TSU", "HUL", "ALO", "STR", "MAG", "ZHO", "BOT"];
        for (var i = 0; i < rest.Length; i++)
        {
            results.Add(Result(rest[i], 7 + i, 6 + i));
        }

        results.Add(Result("RIC", null, 18, Outcome.Retired, status: "Accident", laps: 10));
        results.Add(Result("PER", null, 19, Outcome.Retired, status: "Engine", laps: 20));
        results.Add(Result("SAR", null, 0, Outcome.DidNotStart, status: "Did not start", laps: 0));

        return SaoPauloRace([.. results]);
    }

    public static TrackSession Melbourne2023Session()
    {
        var day = new DateTimeOffset(2023, 4, 2, 0, 0, 0, TimeSpan.Zero);
        RaceControlMessage RedFlag(int hour, int minute) =>
            new(day.AddHours(hour).AddMinutes(minute), null, "Flag", "RED", "RED FLAG");

        return new TrackSession(1, day.AddHours(5), day.AddHours(7), null, [],
            [RedFlag(5, 17), RedFlag(6, 41), RedFlag(7, 0), RedFlag(7, 37)]);
    }

    private static Race SaoPauloRace(ImmutableArray<RaceResult> results) =>
        new(2024, 21, "São Paulo Grand Prix", new DateTimeOffset(2024, 11, 3, 17, 0, 0, TimeSpan.Zero),
            new TimeSpan(2, 6, 54), new Circuit("Autódromo José Carlos Pace", "São Paulo", "Brazil", null),
            "2024 São Paulo Grand Prix", results);
}
