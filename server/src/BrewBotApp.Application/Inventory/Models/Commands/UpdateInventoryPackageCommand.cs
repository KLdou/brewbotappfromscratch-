namespace BrewBotApp.Application.Inventory.Models.Commands;

public sealed record UpdateInventoryPackageCommand(
    string IdempotencyKey,
    Guid PackageId,
    long ExpectedConcurrencyVersion,
    InventoryFieldPatch<string> OriginalName = default,
    InventoryFieldPatch<string> IngredientKind = default,
    InventoryFieldPatch<string> ManufacturerName = default,
    InventoryFieldPatch<string> CountryOfOrigin = default,
    InventoryFieldPatch<string> Form = default,
    InventoryFieldPatch<int?> CropYear = default,
    InventoryFieldPatch<decimal?> AlphaAcidPercent = default,
    InventoryFieldPatch<decimal?> ColorEbc = default,
    InventoryFieldPatch<decimal?> ExtractPercent = default,
    InventoryFieldPatch<string> ExtractBasis = default,
    InventoryFieldPatch<decimal?> MoisturePercent = default,
    InventoryFieldPatch<decimal?> ConcentrationPercent = default,
    InventoryFieldPatch<string> ConcentrationBasis = default,
    InventoryFieldPatch<decimal?> DensityGPerMl = default,
    InventoryFieldPatch<string> GrainState = default,
    InventoryFieldPatch<string> PackageState = default,
    InventoryFieldPatch<DateOnly?> PurchasedOn = default,
    InventoryFieldPatch<DateOnly?> OpenedOn = default,
    InventoryFieldPatch<DateOnly?> BestBefore = default,
    InventoryFieldPatch<DateOnly?> MilledOn = default,
    InventoryFieldPatch<string> StorageLocation = default,
    InventoryFieldPatch<string> Notes = default
);
