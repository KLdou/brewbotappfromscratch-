namespace BrewBotApp.Application.WaterChemistry.Models.Commands;

public sealed record PreparedUpdateWaterProfile(
    string IdempotencyKey,
    string RequestHash,
    Guid WaterProfileId,
    long ExpectedConcurrencyVersion,
    WaterProfileFieldPatch<string> Name,
    WaterProfileFieldPatch<decimal?> CaPpm,
    WaterProfileFieldPatch<decimal?> MgPpm,
    WaterProfileFieldPatch<decimal?> NaPpm,
    WaterProfileFieldPatch<decimal?> ClPpm,
    WaterProfileFieldPatch<decimal?> So4Ppm,
    WaterProfileFieldPatch<decimal?> Hco3Ppm,
    WaterProfileFieldPatch<decimal?> Ph,
    WaterProfileFieldPatch<Guid?> SourceDocumentVersionId,
    WaterProfileFieldPatch<string> Notes
);
