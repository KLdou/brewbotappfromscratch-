using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterProfileSummary(
    Guid WaterProfileId,
    string Name,
    decimal? CaPpm,
    decimal? MgPpm,
    decimal? NaPpm,
    decimal? ClPpm,
    decimal? So4Ppm,
    decimal? Hco3Ppm,
    decimal? Ph,
    WaterSourceStatus ChemistryStatus,
    bool IsPhKnown,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ConcurrencyVersion,
    DateTimeOffset? ArchivedAt
);
