using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RaceAggregator.Infrastructure.Auth;

namespace RaceAggregator.Api.IntegrationTests;

public class ApiFactory : WebApplicationFactory<Program>
{
    private const int TestHashIterations = 1_000;

    private static readonly string DemoHash = PasswordHasher.Hash("demo-pass", TestHashIterations);
    private static readonly string AdminHash = PasswordHasher.Hash("admin-pass", TestHashIterations);

    private readonly IDictionary<string, string?> _extraSettings;
    private readonly string _environment;

    public ApiFactory() : this(new Dictionary<string, string?>(), "Development")
    {
    }

    private ApiFactory(IDictionary<string, string?> extraSettings, string environment)
    {
        _extraSettings = extraSettings;
        _environment = environment;
    }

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
            ["TokenEndpoint:PermitsPerMinute"] = "1000"
        };
        foreach (var (key, value) in _extraSettings)
        {
            settings[key] = value;
        }

        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }
    }

    public ApiFactory WithSettings(IDictionary<string, string?> settings) => new(settings, _environment);

    public ApiFactory WithEnvironment(string environment) => new(_extraSettings, environment);

    // Mints the token through TokenIssuer so that tests of other endpoints don't spend the token endpoint's rate limit (§17).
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
