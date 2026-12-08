namespace BrewBotApp.Application.WaterChemistry.Commands;

internal static class WaterProfileArchiveRequestHash
{
    public static string Compute(
        Guid waterProfileId,
        long expectedConcurrencyVersion,
        string? reason
    )
    {
        var writer = new WaterProfileRequestHashWriter();
        writer.WriteString("ArchiveWaterProfile:v1");
        writer.WriteString(waterProfileId.ToString("D"));
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteNullableString(reason);
        return writer.ComputeHexDigest();
    }
}
