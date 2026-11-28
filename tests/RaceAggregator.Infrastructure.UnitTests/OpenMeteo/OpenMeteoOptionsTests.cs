using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.OpenMeteo;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.OpenMeteo;

public class OpenMeteoOptionsTests
{
    private static ServiceProvider Build(params (string Key, string? Value)[] settings) =>
        new ServiceCollection()
            .AddInfrastructure(DefaultSettings.Load(settings), new FakeEnvironment("Production"))
            .BuildServiceProvider();

    [Fact]
    public void Default_concurrency_is_8()
    {
        using var services = Build();

        services.GetRequiredService<IOptions<OpenMeteoOptions>>().Value.MaxConcurrency.ShouldBe(8);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void Concurrency_must_be_at_least_one(string maxConcurrency)
    {
        using var services = Build(("Sources:OpenMeteo:MaxConcurrency", maxConcurrency));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<OpenMeteoOptions>>().Value);
    }
}
