using BrewBotApp.Application.Inventory.Matching;

namespace BrewBotApp.Application.Inventory;

public interface IInventoryMatchingRepository
{
    Task<string?> GetOwnerTimeZoneAsync(
        Guid ownerId,
        CancellationToken cancellationToken = default
    );

    Task<InventoryMatchingCanonicalInfo?> GetCanonicalIngredientAsync(
        Guid canonicalIngredientId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<InventoryMatchingPackageRecord>> ListCanonicalPackagesAsync(
        Guid ownerId,
        Guid canonicalIngredientId,
        string unit,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<InventoryMatchingPackageRecord>> ListOtherActiveCanonicalPackagesAsync(
        Guid ownerId,
        string ingredientKind,
        Guid excludedCanonicalId,
        string unit,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default
    );

    Task<
        IReadOnlyList<InventoryMatchingReservationRecord>
    > ListActiveReservationsForCanonicalsAsync(
        Guid ownerId,
        IReadOnlyCollection<Guid> canonicalIds,
        IReadOnlyCollection<Guid> packageIds,
        string unit,
        DateOnly asOfDate,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<InventoryCanonicalTagLink>> ListCanonicalTagsAsync(
        IReadOnlyCollection<Guid> canonicalIds,
        CancellationToken cancellationToken = default
    );
}
