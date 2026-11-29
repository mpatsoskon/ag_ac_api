using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Api.IntegrationTests.TestDoubles;
using RaceAggregator.Infrastructure.Auth;
using RaceAggregator.Infrastructure.Http;

namespace RaceAggregator.Api.IntegrationTests;

public class ApiFactory : WebApplicationFactory<Program>
{
    private const int TestHashIterations = 1_000;

    private static readonly string DemoHash = PasswordHasher.Hash("demo-pass", TestHashIterations);
    private static readonly string AdminHash = PasswordHasher.Hash("admin-pass", TestHashIterations);

    private readonly IDictionary<string, string?> _extraSettings;
    private readonly string _environment;
    private readonly Action<IServiceCollection> _services;

    public ApiFactory() : this(new Dictionary<string, string?>(), "Development", _ => { }, new SampleHandler())
    {
    }

    private ApiFactory(
        IDictionary<string, string?> extraSettings,
        string environment,
        Action<IServiceCollection> services,
        HttpMessageHandler network)
    {
        _extraSettings = extraSettings;
        _environment = environment;
        _services = services;
        Network = network;
    }

    /// <summary>The primary handler of every external API's named client, so no test reaches a real API.</summary>
    public HttpMessageHandler Network { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        // UseSetting is visible to configuration read during service registration;
        // ConfigureAppConfiguration is not.
        var settings = new Dictionary<string, string?>
        {
            ["Sources:UserAgent"] = "RaceAggregator-tests/1.0 (+https://example.invalid)",
            ["Auth:Users:0:Username"] = "demo",
            ["Auth:Users:0:PasswordHash"] = DemoHash,
            ["Auth:Users:0:Role"] = "user",
            ["Auth:Users:1:Username"] = "admin",
            ["Auth:Users:1:PasswordHash"] = AdminHash,
            ["Auth:Users:1:Role"] = "admin",
            ["Jwt:SigningKey"] = new string('k', 48),
            ["TokenEndpoint:PermitsPerMinute"] = "1000",
            // Fixed, so a developer's own Redis or fault injection never leaks into a test.
            ["ConnectionStrings:Redis"] = "",
            ["Diagnostics:FaultInjection:Enabled"] = "false",
            // No retry delay and generous buckets, so end-to-end loads never wait on real time.
            ["Sources:Retry:BaseDelayMs"] = "0",
            ["Sources:Jolpica:RateLimit:TokenLimit"] = "1000",
            ["Sources:OpenF1:RateLimit:TokenLimit"] = "1000",
            ["Sources:OpenMeteo:RateLimit:TokenLimit"] = "1000",
            ["Sources:Wikipedia:RateLimit:TokenLimit"] = "1000"
        };
        foreach (var (key, value) in _extraSettings)
        {
            settings[key] = value;
        }

        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            // Set per name: a default for every client loses to a registration's own primary handler, so tests would call the real APIs.
            var apis = services
                .Where(descriptor => !descriptor.IsKeyedService)
                .Select(descriptor => descriptor.ImplementationInstance)
                .OfType<ExternalApiName>()
                .ToList();
            foreach (var api in apis)
            {
                services.AddHttpClient(api.Value).ConfigurePrimaryHttpMessageHandler(() => Network);
            }

            _services(services);
        });
    }

    public ApiFactory WithSettings(IDictionary<string, string?> settings) => new(settings, _environment, _services, Network);

    public ApiFactory WithEnvironment(string environment) => new(_extraSettings, environment, _services, Network);

    public ApiFactory WithServices(Action<IServiceCollection> services) => new(_extraSettings, _environment, services, Network);

    public ApiFactory WithNetwork(HttpMessageHandler network) => new(_extraSettings, _environment, _services, network);

    // Mints the token through TokenIssuer so that tests of other endpoints don't spend the token endpoint's rate limit.
    public Task<HttpClient> CreateClientAs(string username)
    {
        var users = Services.GetRequiredService<IOptions<DemoUserOptions>>().Value.Users;
        var entry = users.Single(u => u.Username == username);
        var token = Services.GetRequiredService<TokenIssuer>().Issue(new DemoUser(entry.Username, entry.Role));

        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token.AccessToken);
        return Task.FromResult(client);
    }
}
