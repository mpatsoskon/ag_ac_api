using RaceAggregator.Application.Sources;

namespace RaceAggregator.Api.Contracts;

/// <summary>How complete one data section is, and which provider served it.</summary>
public sealed record SourceResponse(string Section, string Provider, DataOrigin? Origin, SectionState Status, string? Detail)
{
    public static SourceResponse From(SectionStatus status) =>
        new(status.Section, status.Provider, status.Origin, status.Status, status.Detail);
}
