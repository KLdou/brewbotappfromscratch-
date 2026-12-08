using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterProfileDetails(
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
    IReadOnlyList<string> KnownIons,
    IReadOnlyList<string> UnknownIons,
    bool IsPhKnown,
    Guid? SourceDocumentVersionId,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ConcurrencyVersion,
    DateTimeOffset? ArchivedAt
);
