namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionStepStartRequestHash
{
    private const string tag = "brew-session-step-start:v1";

    public static string Compute(
        Guid brewSessionId,
        Guid stepId,
        long expectedSessionConcurrencyVersion,
        long? expectedStepConcurrencyVersion,
        DateTimeOffset? occurredAt,
        string? notes
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(tag);
        writer.WriteGuid(brewSessionId);
        writer.WriteGuid(stepId);
        writer.WriteInt64(expectedSessionConcurrencyVersion);
        writer.WriteNullableInt64(expectedStepConcurrencyVersion);
        writer.WriteNullableUtcDateTimeOffset(occurredAt);
        writer.WriteNullableString(notes);
        return writer.ComputeHexHash();
    }
}
