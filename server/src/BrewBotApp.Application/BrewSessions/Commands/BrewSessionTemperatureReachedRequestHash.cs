namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionTemperatureReachedRequestHash
{
    private const string tag = "brew-session-temp-reached:v1";

    public static string Compute(
        Guid brewSessionId,
        Guid stepId,
        long expectedSessionConcurrencyVersion,
        long? expectedStepConcurrencyVersion,
        DateTimeOffset? reachedAt,
        decimal? reportedTemperatureC,
        bool autoStartNextStep,
        string? notes
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(tag);
        writer.WriteGuid(brewSessionId);
        writer.WriteGuid(stepId);
        writer.WriteInt64(expectedSessionConcurrencyVersion);
        writer.WriteNullableInt64(expectedStepConcurrencyVersion);
        writer.WriteNullableUtcDateTimeOffset(reachedAt);
        writer.WriteNullableDecimal(reportedTemperatureC);
        writer.WriteBool(autoStartNextStep);
        writer.WriteNullableString(notes);
        return writer.ComputeHexHash();
    }
}
