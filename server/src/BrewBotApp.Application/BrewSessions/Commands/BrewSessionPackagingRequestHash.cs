using System.Globalization;
using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionPackagingRequestHash
{
    public static string Compute(PreparedRecordBrewPackaging command)
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("BrewSessionRecordPackaging");
        writer.WriteGuid(command.BrewSessionId);
        writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
        writer.WriteInt32(command.Entries.Count);
        foreach (var entry in command.Entries)
        {
            writer.WriteString(entry.ContainerKind);
            writer.WriteInt32(entry.FilledCount);
            writer.WriteNullableDecimal(entry.NominalVolumeMl);
        }

        writer.WriteNullableString(
            command.PackagedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        );
        writer.WriteNullableUtcDateTimeOffset(command.OccurredAt);
        writer.WriteBool(command.TransitionToPackaging);
        writer.WriteInt32(command.ReleaseEquipmentUseIds.Count);
        foreach (var id in command.ReleaseEquipmentUseIds)
        {
            writer.WriteGuid(id);
        }

        writer.WriteNullableString(command.Notes);
        return writer.ComputeHexHash();
    }
}
