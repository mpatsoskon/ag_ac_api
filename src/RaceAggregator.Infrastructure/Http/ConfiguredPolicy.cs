using Microsoft.Extensions.Configuration;

namespace RaceAggregator.Infrastructure.Http;

public static class ConfiguredPolicy
{
    public static ExternalApiPolicy Read<TOptions>(IConfiguration configuration, string sectionName)
        where TOptions : ExternalApiOptions, new()
    {
        // AddExternalApi needs the policy at registration, before IOptions exists; the bound options still validate these values at startup.
        var api = configuration.GetSection(sectionName).Get<TOptions>() ?? new TOptions();
        var sources = configuration.GetSection(SourcesOptions.SectionName).Get<SourcesOptions>() ?? new SourcesOptions();
        return api.ToPolicy(sources);
    }
}
