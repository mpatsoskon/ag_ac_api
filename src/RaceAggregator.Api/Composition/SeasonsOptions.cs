using System.ComponentModel.DataAnnotations;

namespace RaceAggregator.Api.Composition;

public sealed class SeasonsOptions
{
    public const string SectionName = "Seasons";

    // Jolpica has no race start times before 2005.
    [Range(2005, 2100)]
    public int Min { get; set; } = 2007;
}
