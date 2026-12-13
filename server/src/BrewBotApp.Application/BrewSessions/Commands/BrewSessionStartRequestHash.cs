namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionStartRequestHash
{
    private const string tag = "brew-session-start:v1";

    public static string Compute(
        Guid brewPlanId,
        long expectedPlanConcurrencyVersion,
        bool confirmStartWithShortfalls,
        string? name,
        DateTimeOffset? startedAt,
        string? internalNotes,
        string? publicNotes
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(tag);
        writer.WriteGuid(brewPlanId);
        writer.WriteInt64(expectedPlanConcurrencyVersion);
        writer.WriteBool(confirmStartWithShortfalls);
        writer.WriteNullableString(name);
        writer.WriteNullableUtcDateTimeOffset(startedAt);
        writer.WriteNullableString(internalNotes);
        writer.WriteNullableString(publicNotes);
        return writer.ComputeHexHash();
    }
}
