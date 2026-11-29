using System.Text.Json;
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

internal sealed record OpenF1MeetingRow(
    [property: JsonPropertyName("meeting_key")] int MeetingKey,
    [property: JsonPropertyName("meeting_name")] string? MeetingName,
    [property: JsonPropertyName("is_cancelled")] bool IsCancelled);

// Across a season's sessions, duration and gap_to_leader hold a number, null, a lapped car's "+1 LAP",
// or one entry per Qualifying part.
internal sealed record OpenF1ResultRow(
    [property: JsonPropertyName("session_key")] int SessionKey,
    [property: JsonPropertyName("driver_number")] int DriverNumber,
    [property: JsonPropertyName("position")] int? Position,
    [property: JsonPropertyName("number_of_laps")] int? NumberOfLaps,
    [property: JsonPropertyName("dnf")] bool Dnf,
    [property: JsonPropertyName("dns")] bool Dns,
    [property: JsonPropertyName("dsq")] bool Dsq,
    [property: JsonPropertyName("duration")] JsonElement Duration,
    [property: JsonPropertyName("gap_to_leader")] JsonElement GapToLeader);

/// <param name="SessionKey">The qualifying session the grid came from.</param>
internal sealed record OpenF1GridRow(
    [property: JsonPropertyName("meeting_key")] int MeetingKey,
    [property: JsonPropertyName("session_key")] int SessionKey,
    [property: JsonPropertyName("driver_number")] int DriverNumber,
    [property: JsonPropertyName("position")] int Position);

internal sealed record OpenF1DriverRow(
    [property: JsonPropertyName("session_key")] int SessionKey,
    [property: JsonPropertyName("driver_number")] int DriverNumber,
    [property: JsonPropertyName("name_acronym")] string? NameAcronym,
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("team_name")] string? TeamName);
