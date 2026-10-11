namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackageDetails(
    InventoryPackageSummary Package,
    decimal InitialAmount,
    string? ManufacturerName,
    string? CountryOfOrigin,
    string? Form,
    int? CropYear,
    decimal? ColorEbc,
    decimal? ExtractPercent,
    string? ExtractBasis,
    decimal? MoisturePercent,
    decimal? ConcentrationPercent,
    string? ConcentrationBasis,
    decimal? DensityGPerMl,
    string? GrainState,
    DateOnly? PurchasedOn,
    DateOnly? MilledOn,
    string? StorageLocation,
    string? Notes,
    DateTimeOffset UpdatedAt
);
