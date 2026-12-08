namespace BrewBotApp.Application.WaterChemistry.Models.Commands;

public sealed record CreateWaterProfileCommand(
    string IdempotencyKey,
    string Name,
    decimal? CaPpm = null,
    decimal? MgPpm = null,
    decimal? NaPpm = null,
    decimal? ClPpm = null,
    decimal? So4Ppm = null,
    decimal? Hco3Ppm = null,
    decimal? Ph = null,
    Guid? SourceDocumentVersionId = null,
    string? Notes = null
);
