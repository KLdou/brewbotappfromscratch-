namespace BrewBotApp.Application.Equipment.Commands;

internal static class EquipmentSetPowersRequestHash
{
    public static string Compute(
        Guid equipmentId,
        long expectedConcurrencyVersion,
        IReadOnlyList<int> powerWatts
    )
    {
        var writer = new EquipmentRequestHashWriter();
        writer.WriteString("SetEquipmentPowers:v1");
        writer.WriteString(equipmentId.ToString("D"));
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteInt32List(powerWatts);
        return writer.ComputeHexDigest();
    }
}
