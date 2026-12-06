namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPackageMatchResult(
    Guid TargetCanonicalIngredientId,
    string TargetCanonicalName,
    string TargetIngredientKind,
    bool TargetCanonicalIsActive,
    decimal RequiredAmount,
    string Unit,
    DateOnly AsOfDate,
    InventoryMatchSelectionOutcome SelectionOutcome,
    Guid? RecommendedPackageId,
    bool RequiresReservationConfirmation,
    bool HasDifferingSameCanonicalProperties,
    decimal SameCanonicalUsablePhysicalAmount,
    decimal SameCanonicalReservedAmount,
    decimal SameCanonicalFreeUsableAmount,
    IReadOnlyList<InventoryPackageMatchCandidate> SameCanonicalPackages,
    IReadOnlyList<InventoryPackageMatchCandidate> ExpiredSameCanonicalPackages,
    bool SubstitutesEvaluated,
    int TotalMatchingSubstitutes,
    IReadOnlyList<InventorySubstituteMatchGroup> Substitutes,
    IReadOnlyList<string> Warnings
);
