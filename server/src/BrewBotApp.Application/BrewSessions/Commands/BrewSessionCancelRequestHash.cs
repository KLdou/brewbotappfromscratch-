using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionCancelRequestHash
{
    public static string Compute(PreparedCancelBrewSession command)
    {
        var writer = new BrewSessionRequestHashWriter();
        if (command.ConfirmedPreviewHash is null)
        {
            writer.WriteString("BrewSessionCancel");
            writer.WriteGuid(command.BrewSessionId);
            writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
            writer.WriteBool(command.ConfirmCancellation);
            writer.WriteNullableUtcDateTimeOffset(command.CancelledAt);
            writer.WriteNullableString(command.Reason);
            writer.WriteNullableString(command.Notes);
            return writer.ComputeHexHash();
        }

        writer.WriteString("BrewSessionCancel:v2");
        writer.WriteGuid(command.BrewSessionId);
        writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
        writer.WriteBool(command.ConfirmCancellation);
        writer.WriteNullableUtcDateTimeOffset(command.CancelledAt);
        writer.WriteNullableString(command.Reason);
        writer.WriteNullableString(command.Notes);
        writer.WriteString(command.ConfirmedPreviewHash);
        return writer.ComputeHexHash();
    }
}
