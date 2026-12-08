namespace BrewBotApp.Application.Equipment.Commands;

internal static class EquipmentArchiveRequestHash
{
    public static string Compute(Guid equipmentId, long expectedConcurrencyVersion, string? reason)
    {
        var writer = new EquipmentRequestHashWriter();
        writer.WriteString("ArchiveEquipment:v1");
        writer.WriteString(equipmentId.ToString("D"));
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteNullableString(reason);
        return writer.ComputeHexDigest();
    }
}
