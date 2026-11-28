using System.Globalization;

namespace RaceAggregator.Domain.Races;

public static class Outcomes
{
    public static Outcome FromJolpica(string positionText, string status, int laps)
    {
        if (positionText == "D" || status == "Disqualified")
        {
            return Outcome.Disqualified;
        }

        if (status == "Did not start" || (positionText == "W" && laps == 0))
        {
            return Outcome.DidNotStart;
        }

        if (!IsNumber(positionText))
        {
            return Outcome.Retired;
        }

        // A classified car can still have retired: Magnussen, Turkey 2020, "Withdrew" on lap 55, 17th.
        return status == "Finished" || status == "Lapped" || IsLapsDown(status)
            ? Outcome.Finished
            : Outcome.Retired;
    }

    public static Outcome FromOpenF1(bool dsq, bool dns, bool dnf, int? position)
    {
        if (dsq)
        {
            return Outcome.Disqualified;
        }

        if (dns)
        {
            return Outcome.DidNotStart;
        }

        if (dnf)
        {
            return Outcome.Retired;
        }

        // Austin 2023's disqualifications carry no flag, only a missing position.
        return position is null ? Outcome.Disqualified : Outcome.Finished;
    }

    public static int? JolpicaPosition(string positionText, Outcome outcome) =>
        outcome != Outcome.Disqualified
        && int.TryParse(positionText, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
            ? position
            : null;

    private static bool IsNumber(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static bool IsLapsDown(string status) =>
        status.Length > 1
        && status[0] == '+'
        && (status.EndsWith(" Laps", StringComparison.Ordinal) || status.EndsWith(" Lap", StringComparison.Ordinal))
        && int.TryParse(status.AsSpan(1, status.IndexOf(' ', StringComparison.Ordinal) - 1),
            NumberStyles.None, CultureInfo.InvariantCulture, out _);
}
