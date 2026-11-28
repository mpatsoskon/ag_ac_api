using RaceAggregator.Domain.Weather;
using RaceAggregator.Domain.Windows;

namespace RaceAggregator.Domain.UnitTests.Weather;

public class WeatherCalculatorTests
{
    private static DateTimeOffset At(string time, string day = "2024-05-01") =>
        DateTimeOffset.Parse($"{day}T{time}:00Z", System.Globalization.CultureInfo.InvariantCulture);

    private static RaceWindow Window(string start, int minutes, string day = "2024-05-01") =>
        new(At(start, day), At(start, day).AddMinutes(minutes));

    private static HourlyReading Record(string time, double precipitation, double gust = 0, double temperature = 0, double wind = 0, string day = "2024-05-01") =>
        new(At(time, day), temperature, precipitation, wind, gust, null);

    private static readonly HourlyReading[] FourRecords =
    [
        Record("13:00", 1.0), Record("14:00", 2.0), Record("15:00", 3.0), Record("16:00", 4.0),
    ];

    [Theory]
    [InlineData("13:00", 60, 2.0)]
    [InlineData("13:30", 60, 2.5)]
    [InlineData("13:45", 60, 2.75)]
    public void Rain_is_weighted_by_overlap(string start, int minutes, double expectedMm) =>
        WeatherCalculator.Summarize(FourRecords, Window(start, minutes))!.PrecipitationMm!.Value.ShouldBe(expectedMm, 1e-9);

    [Fact]
    public void Window_crossing_midnight_needs_both_days()
    {
        HourlyReading[] records =
        [
            Record("23:00", 9.0), Record("00:00", 1.0, day: "2024-05-02"), Record("01:00", 2.0, day: "2024-05-02"),
            Record("02:00", 9.0, day: "2024-05-02"),
        ];
        WeatherCalculator.Summarize(records, Window("23:30", 90))!.PrecipitationMm!.Value.ShouldBe(2.5, 1e-9);
    }

    [Fact]
    public void Gusts_use_the_same_records_as_rain()
    {
        HourlyReading[] records = [Record("13:00", 0, gust: 90), Record("14:00", 0, gust: 40), Record("15:00", 0, gust: 55), Record("16:00", 0, gust: 99)];
        WeatherCalculator.Summarize(records, Window("13:00", 60))!.MaxGustKmh.ShouldBe(40);
        WeatherCalculator.Summarize(records, Window("13:30", 60))!.MaxGustKmh.ShouldBe(55);
    }

    [Fact]
    public void Temperature_uses_instants_at_or_around_the_window()
    {
        HourlyReading[] records =
        [
            Record("12:00", 0, temperature: 100, wind: 100), Record("13:00", 0, temperature: 10, wind: 20),
            Record("14:00", 0, temperature: 20, wind: 30), Record("15:00", 0, temperature: 30, wind: 25),
            Record("16:00", 0, temperature: 100, wind: 100),
        ];
        var summary = WeatherCalculator.Summarize(records, Window("13:30", 60))!;
        summary.TemperatureC!.Value.ShouldBe(20.0, 1e-9);   // 13:00, 14:00, 15:00
        summary.MaxWindKmh.ShouldBe(30);
    }

    [Fact]
    public void No_overlapping_record_gives_no_summary() =>
        WeatherCalculator.Summarize(FourRecords, Window("20:00", 60)).ShouldBeNull();

    [Fact]
    public void A_missing_value_does_not_discard_the_others()
    {
        HourlyReading[] records = [new(At("14:00"), 15, null, 12, 30, null)];
        var summary = WeatherCalculator.Summarize(records, Window("13:00", 60))!;
        summary.PrecipitationMm.ShouldBeNull();
        summary.TemperatureC.ShouldBe(15);
        summary.MaxGustKmh.ShouldBe(30);
    }

    [Fact]
    public void Hourly_keeps_one_hour_either_side()
    {
        var kept = WeatherCalculator.Hourly(FourRecords, Window("14:30", 30));   // 14:30 - 15:00 -> 13:30 .. 16:00
        kept.Select(r => r.Time).ShouldBe([At("14:00"), At("15:00"), At("16:00")]);
    }
}
