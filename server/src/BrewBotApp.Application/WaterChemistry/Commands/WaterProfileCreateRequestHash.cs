namespace BrewBotApp.Application.WaterChemistry.Commands;

internal static class WaterProfileCreateRequestHash
{
    public static string Compute(
        string name,
        decimal? caPpm,
        decimal? mgPpm,
        decimal? naPpm,
        decimal? clPpm,
        decimal? so4Ppm,
        decimal? hco3Ppm,
        decimal? ph,
        Guid? sourceDocumentVersionId,
        string? notes
    )
    {
        var writer = new WaterProfileRequestHashWriter();
        writer.WriteString("CreateWaterProfile:v1");
        writer.WriteString(name);
        writer.WriteNullableDecimal(caPpm);
        writer.WriteNullableDecimal(mgPpm);
        writer.WriteNullableDecimal(naPpm);
        writer.WriteNullableDecimal(clPpm);
        writer.WriteNullableDecimal(so4Ppm);
        writer.WriteNullableDecimal(hco3Ppm);
        writer.WriteNullableDecimal(ph);
        writer.WriteNullableGuid(sourceDocumentVersionId);
        writer.WriteNullableString(notes);
        return writer.ComputeHexDigest();
    }
}
