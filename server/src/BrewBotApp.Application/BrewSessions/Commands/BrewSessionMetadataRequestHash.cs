using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionMetadataRequestHash
{
    private const string tag = "brew-session-update-metadata:v1";

    public static string Compute(
        Guid brewSessionId,
        long expectedConcurrencyVersion,
        BrewSessionFieldPatch<string?> name,
        BrewSessionFieldPatch<string?> internalNotes,
        BrewSessionFieldPatch<string?> publicNotes
    )
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(tag);
        writer.WriteGuid(brewSessionId);
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteNullableStringPatch(name);
        writer.WriteNullableStringPatch(internalNotes);
        writer.WriteNullableStringPatch(publicNotes);
        return writer.ComputeHexHash();
    }
}
