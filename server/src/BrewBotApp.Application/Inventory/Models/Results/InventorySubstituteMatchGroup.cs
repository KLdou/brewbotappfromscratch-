namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventorySubstituteMatchGroup(
    Guid CanonicalIngredientId,
    string CanonicalName,
    string IngredientKind,
    InventorySubstituteMatchBasis MatchBasis,
    IReadOnlyList<string> SharedTagKeys,
    IReadOnlyList<string> SharedTagNames,
    decimal TotalUsablePhysicalAmount,
    decimal TotalReservedAmount,
    decimal FreeUsableAmount,
    string Unit,
    bool CoversRequiredFreely,
    IReadOnlyList<InventoryPackageMatchCandidate> Packages
);
