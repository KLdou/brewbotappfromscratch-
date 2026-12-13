namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionStepCompleteRequestHash
{
    private const string tag = "brew-session-step-complete:v1";

    public static string Compute(
        Guid brewSessionId,
        Guid stepId,
        long expectedSessionConcurrencyVersion,
        long? expectedStepConcurrencyVersion,
        DateTimeOffset? occurredAt,
        DateTimeOffset? actualStartAt,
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
        writer.WriteNullableUtcDateTimeOffset(actualStartAt);
        writer.WriteNullableString(notes);
        return writer.ComputeHexHash();
    }
}
