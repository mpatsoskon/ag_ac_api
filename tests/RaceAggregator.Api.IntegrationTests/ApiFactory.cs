using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RaceAggregator.Api.IntegrationTests;

public class ApiFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // UseSetting is visible to configuration read during service registration;
        // ConfigureAppConfiguration is not.
        builder.UseSetting("Sources:UserAgent", "RaceAggregator-tests/1.0 (+https://example.invalid)");
    }
}
