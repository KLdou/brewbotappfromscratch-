namespace BrewBotApp.Application.WaterChemistry.Models.Commands;

public sealed record PreparedCreateWaterProfile(
    string IdempotencyKey,
    string RequestHash,
    string Name,
    decimal? CaPpm,
    decimal? MgPpm,
    decimal? NaPpm,
    decimal? ClPpm,
    decimal? So4Ppm,
    decimal? Hco3Ppm,
    decimal? Ph,
    Guid? SourceDocumentVersionId,
    string? Notes
);
