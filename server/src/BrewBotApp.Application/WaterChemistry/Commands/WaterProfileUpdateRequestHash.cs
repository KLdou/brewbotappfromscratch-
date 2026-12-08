using BrewBotApp.Application.WaterChemistry.Models.Commands;

namespace BrewBotApp.Application.WaterChemistry.Commands;

internal static class WaterProfileUpdateRequestHash
{
    public static string Compute(
        Guid waterProfileId,
        long expectedConcurrencyVersion,
        WaterProfileFieldPatch<string> name,
        WaterProfileFieldPatch<decimal?> caPpm,
        WaterProfileFieldPatch<decimal?> mgPpm,
        WaterProfileFieldPatch<decimal?> naPpm,
        WaterProfileFieldPatch<decimal?> clPpm,
        WaterProfileFieldPatch<decimal?> so4Ppm,
        WaterProfileFieldPatch<decimal?> hco3Ppm,
        WaterProfileFieldPatch<decimal?> ph,
        WaterProfileFieldPatch<Guid?> sourceDocumentVersionId,
        WaterProfileFieldPatch<string> notes
    )
    {
        var writer = new WaterProfileRequestHashWriter();
        writer.WriteString("UpdateWaterProfile:v1");
        writer.WriteString(waterProfileId.ToString("D"));
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteStringPatch(name);
        writer.WriteDecimalPatch(caPpm);
        writer.WriteDecimalPatch(mgPpm);
        writer.WriteDecimalPatch(naPpm);
        writer.WriteDecimalPatch(clPpm);
        writer.WriteDecimalPatch(so4Ppm);
        writer.WriteDecimalPatch(hco3Ppm);
        writer.WriteDecimalPatch(ph);
        writer.WriteGuidPatch(sourceDocumentVersionId);
        writer.WriteStringPatch(notes);
        return writer.ComputeHexDigest();
    }
}
