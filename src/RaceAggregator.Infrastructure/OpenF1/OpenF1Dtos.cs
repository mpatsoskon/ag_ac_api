using System.Text.Json.Serialization;

namespace RaceAggregator.Infrastructure.OpenF1;

// The value-type fields are never null in OpenF1's 2023 to 2025 data; a null there fails deserialization, and the season with it, as a provider error.

internal sealed record OpenF1SessionRow(
    [property: JsonPropertyName("session_key")] int SessionKey,
    [property: JsonPropertyName("meeting_key")] int MeetingKey,
    [property: JsonPropertyName("session_name")] string? SessionName,
    [property: JsonPropertyName("date_start")] DateTimeOffset DateStart,
    [property: JsonPropertyName("date_end")] DateTimeOffset DateEnd,
    [property: JsonPropertyName("is_cancelled")] bool IsCancelled,
    [property: JsonPropertyName("location")] string? Location,
    [property: JsonPropertyName("country_name")] string? CountryName,
    [property: JsonPropertyName("circuit_short_name")] string? CircuitShortName);

internal sealed record OpenF1WeatherRow(
    [property: JsonPropertyName("session_key")] int SessionKey,
    [property: JsonPropertyName("date")] DateTimeOffset Date,
    [property: JsonPropertyName("rainfall")] int Rainfall);

internal sealed record OpenF1RaceControlRow(
    [property: JsonPropertyName("session_key")] int SessionKey,
    [property: JsonPropertyName("date")] DateTimeOffset Date,
    [property: JsonPropertyName("lap_number")] int? LapNumber,
    [property: JsonPropertyName("category")] string? Category,
    [property: JsonPropertyName("flag")] string? Flag,
    [property: JsonPropertyName("message")] string? Message);
