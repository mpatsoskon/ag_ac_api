using Microsoft.Extensions.Configuration;

namespace RaceAggregator.Infrastructure.UnitTests.TestDoubles;

/// <summary>The Api project's <c>appsettings.json</c>, linked into the test output, with optional overrides on top.</summary>
public static class DefaultSettings
{
    public static IConfiguration Load(params (string Key, string? Value)[] overrides) => new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "Defaults", "appsettings.json"))
        .AddInMemoryCollection(overrides.Select(o => KeyValuePair.Create(o.Key, o.Value)))
        .Build();
}
