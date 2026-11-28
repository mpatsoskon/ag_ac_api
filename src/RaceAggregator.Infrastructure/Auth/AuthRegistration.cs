using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RaceAggregator.Infrastructure.Auth;

public static class AuthRegistration
{
    public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>>(new SigningKeyValidation(environment));
        services.AddOptions<TokenEndpointOptions>().Bind(configuration.GetSection(TokenEndpointOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<DemoUserOptions>().Bind(configuration.GetSection(DemoUserOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(sp => SigningKey.Create(
            sp.GetRequiredService<IOptions<JwtOptions>>().Value,
            environment,
            sp.GetRequiredService<ILoggerFactory>().CreateLogger<SigningKey>()));
        services.AddSingleton<TokenIssuer>();
        services.AddSingleton<DemoUserAuthenticator>(sp =>
            new DemoUserAuthenticator(sp.GetRequiredService<IOptions<DemoUserOptions>>()));
        return services;
    }
}
