namespace BrewBotApp.Application.Recipes;

internal static class HopStepTiming
{
    public static int? ResolveDurationSeconds(
        int? stepDurationSeconds,
        int? stepRelativeOffsetSeconds,
        int? parentDurationSeconds
    )
    {
        if (stepDurationSeconds.HasValue)
        {
            return stepDurationSeconds.Value;
        }

        if (!parentDurationSeconds.HasValue)
        {
            return null;
        }

        if (!stepRelativeOffsetSeconds.HasValue)
        {
            return parentDurationSeconds.Value;
        }

        return parentDurationSeconds.Value >= stepRelativeOffsetSeconds.Value
            ? parentDurationSeconds.Value - stepRelativeOffsetSeconds.Value
            : null;
    }

    public static decimal? ResolveTemperatureC(
        decimal? stepMinC,
        decimal? stepMaxC,
        decimal? parentMinC,
        decimal? parentMaxC
    ) =>
        ResolveSingleStepTemperatureC(stepMinC, stepMaxC)
        ?? ResolveSingleStepTemperatureC(parentMinC, parentMaxC);

    private static decimal? ResolveSingleStepTemperatureC(decimal? minC, decimal? maxC)
    {
        if (minC.HasValue && maxC.HasValue)
        {
            return (minC.Value + maxC.Value) / 2m;
        }

        return minC ?? maxC;
    }
}
