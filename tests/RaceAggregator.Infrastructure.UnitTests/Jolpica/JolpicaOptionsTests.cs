using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.Http;
using RaceAggregator.Infrastructure.Jolpica;

namespace RaceAggregator.Infrastructure.UnitTests.Jolpica;

public class JolpicaOptionsTests
{
    private static ServiceProvider Build(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();
        return new ServiceCollection().AddJolpica(configuration).BuildServiceProvider();
    }

    [Fact]
    public void Out_of_range_nested_rate_limit_fails_validation()
    {
        using var services = Build(
            ("Sources:UserAgent", "test (+https://example.test)"),
            ("Sources:Jolpica:RateLimit:PeriodSeconds", "0"));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<JolpicaOptions>>().Value);
    }

    [Fact]
    public void Out_of_range_nested_retry_fails_validation()
    {
        using var services = Build(
            ("Sources:UserAgent", "test (+https://example.test)"),
            ("Sources:Retry:BaseDelayMs", "-1"));

        Should.Throw<OptionsValidationException>(() => services.GetRequiredService<IOptions<SourcesOptions>>().Value);
    }
}
