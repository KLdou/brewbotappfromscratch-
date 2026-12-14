using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionEquipmentTransferRequestHash
{
    public static string Compute(PreparedRecordBrewEquipmentTransfer command)
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("BrewSessionRecordEquipmentTransfer");
        writer.WriteGuid(command.BrewSessionId);
        writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
        writer.WriteString(command.TransferKind);
        writer.WriteNullableString(command.SourceEquipmentUseId?.ToString("D"));
        writer.WriteNullableString(command.TargetEquipmentId?.ToString("D"));
        writer.WriteNullableString(command.TargetPlanEquipmentId?.ToString("D"));
        writer.WriteNullableString(command.TargetRole);
        writer.WriteNullableDecimal(command.TransferredVolumeMl);
        writer.WriteNullableUtcDateTimeOffset(command.OccurredAt);
        writer.WriteNullableString(command.Notes);
        return writer.ComputeHexHash();
    }
}
