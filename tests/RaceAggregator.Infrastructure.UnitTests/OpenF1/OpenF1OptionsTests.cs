using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.OpenF1;
using RaceAggregator.Infrastructure.UnitTests.TestDoubles;

namespace RaceAggregator.Infrastructure.UnitTests.OpenF1;

public class OpenF1OptionsTests
{
    private static ServiceProvider Build(params (string Key, string? Value)[] settings) =>
        new ServiceCollection()
            .AddInfrastructure(DefaultSettings.Load(settings), new FakeEnvironment("Production"))
            .BuildServiceProvider();

    [Fact]
    public void Default_first_season_is_2023()
    {
        using var services = Build();

        services.GetRequiredService<IOptions<OpenF1Options>>().Value.FirstSeason.ShouldBe(2023);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2017")]
    [InlineData("2101")]
    public void First_season_must_be_set_to_a_plausible_year(string? firstSeason)
    {
        using var services = Build(("Sources:OpenF1:FirstSeason", firstSeason));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<OpenF1Options>>().Value);
    }
}
