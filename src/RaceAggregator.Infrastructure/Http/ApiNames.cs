namespace RaceAggregator.Infrastructure.Http;

public static class ApiNames
{
    public const string Jolpica = "jolpica";
    public const string OpenF1 = "openf1";
    public const string OpenMeteo = "open-meteo";
    public const string Wikipedia = "wikipedia";
}

public sealed record ExternalApiName(string Value);
