using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RaceAggregator.Infrastructure.Auth;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.Jolpica;

namespace RaceAggregator.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddAuth(configuration, environment);
        services.AddJolpica(configuration);
        services.AddCaching(configuration);
        return services;
    }
}
