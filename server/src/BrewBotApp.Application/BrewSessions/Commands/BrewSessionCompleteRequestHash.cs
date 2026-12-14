using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionCompleteRequestHash
{
    public static string Compute(PreparedCompleteBrewSession command)
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("BrewSessionComplete");
        writer.WriteGuid(command.BrewSessionId);
        writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
        writer.WriteNullableUtcDateTimeOffset(command.CompletedAt);
        writer.WriteInt32(command.ReleaseEquipmentUseIds.Count);
        foreach (var id in command.ReleaseEquipmentUseIds)
        {
            writer.WriteGuid(id);
        }

        writer.WriteNullableString(command.Notes);
        return writer.ComputeHexHash();
    }
}
