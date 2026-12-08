namespace BrewBotApp.Application.WaterChemistry.Models.Commands;

public sealed record UpdateWaterProfileCommand(
    string IdempotencyKey,
    Guid WaterProfileId,
    long ExpectedConcurrencyVersion,
    WaterProfileFieldPatch<string> Name = default,
    WaterProfileFieldPatch<decimal?> CaPpm = default,
    WaterProfileFieldPatch<decimal?> MgPpm = default,
    WaterProfileFieldPatch<decimal?> NaPpm = default,
    WaterProfileFieldPatch<decimal?> ClPpm = default,
    WaterProfileFieldPatch<decimal?> So4Ppm = default,
    WaterProfileFieldPatch<decimal?> Hco3Ppm = default,
    WaterProfileFieldPatch<decimal?> Ph = default,
    WaterProfileFieldPatch<Guid?> SourceDocumentVersionId = default,
    WaterProfileFieldPatch<string> Notes = default
);
