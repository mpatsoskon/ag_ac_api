namespace RaceAggregator.Infrastructure.UnitTests.TestDoubles;

public static class SampleFiles
{
    public static string Read(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", name));
}
