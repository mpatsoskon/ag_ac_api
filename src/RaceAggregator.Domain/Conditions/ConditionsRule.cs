using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;

namespace RaceAggregator.Domain.Conditions;

public static class ConditionsRule
{
    public static RaceConditions? Decide(TrackMetrics? track, WeatherSummary? weather, ConditionsThresholds thresholds)
    {
        var trackVerdict = track?.RainShare is { } share ? Verdict(share >= thresholds.TrackWetMinShare) : (WetDry?)null;
        var modelVerdict = weather?.PrecipitationMm is { } mm ? Verdict(mm >= thresholds.ModelWetMinMm) : (WetDry?)null;

        if (trackVerdict is { } fromTrack)
        {
            return new RaceConditions(fromTrack, ConditionsBasis.TrackSensor, trackVerdict, modelVerdict);
        }

        return modelVerdict is { } fromModel
            ? new RaceConditions(fromModel, ConditionsBasis.WeatherModel, trackVerdict, modelVerdict)
            : null;
    }

    private static WetDry Verdict(bool wet) => wet ? WetDry.Wet : WetDry.Dry;
}
