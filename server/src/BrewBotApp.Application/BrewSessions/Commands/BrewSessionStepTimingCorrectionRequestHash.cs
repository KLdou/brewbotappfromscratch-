using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionStepTimingCorrectionRequestHash
{
    private const string tag = "brew-session-step-correct-timing:v1";

    public static string Compute(
        Guid brewSessionId,
        Guid stepId,
        long expectedSessionConcurrencyVersion,
        long? expectedStepConcurrencyVersion,
        BrewSessionFieldPatch<DateTimeOffset> actualStartAt,
        BrewSessionFieldPatch<DateTimeOffset> actualEndAt,
        string? reason
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(tag);
        writer.WriteGuid(brewSessionId);
        writer.WriteGuid(stepId);
        writer.WriteInt64(expectedSessionConcurrencyVersion);
        writer.WriteNullableInt64(expectedStepConcurrencyVersion);
        writer.WriteDateTimeOffsetPatch(actualStartAt);
        writer.WriteDateTimeOffsetPatch(actualEndAt);
        writer.WriteNullableString(reason);
        return writer.ComputeHexHash();
    }
}
