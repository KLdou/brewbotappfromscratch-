using BrewBotApp.Application.Canonical;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Tests.Inventory;

internal sealed class ActorFake : IApplicationActorContext
{
    private readonly Guid userId;

    public ActorFake(Guid userId)
    {
        this.userId = userId;
    }

    public int UserIdReadCount { get; private set; }

    public Guid UserId
    {
        get
        {
            this.UserIdReadCount++;
            return this.userId;
        }
    }

    public bool CanMutateDomain => false;
}

internal sealed class InventoryRepositoryFake(IReadOnlyList<InventoryIngredientBalance> balances)
    : IInventoryRepository
{
    public List<(
        Guid OwnerId,
        InventoryBalanceFilter Filter,
        CancellationToken Token
    )> Calls { get; } = [];
    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
        Guid ownerId,
        InventoryBalanceFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        Calls.Add((ownerId, filter, cancellationToken));
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<InventoryIngredientBalance>>(Failure);
        }

        return Task.FromResult(balances);
    }

    public Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    ) => Unsupported<IReadOnlyList<InventoryPackageSummary>>();

    public Task<InventoryPackageDetails?> GetPackageAsync(
        Guid ownerId,
        Guid packageId,
        bool includeArchived = false,
        CancellationToken cancellationToken = default
    ) => Unsupported<InventoryPackageDetails?>();

    public Task<InventoryPackageHistoryPage?> GetPackageHistoryAsync(
        Guid ownerId,
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    ) => Unsupported<InventoryPackageHistoryPage?>();

    public Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    ) => Unsupported<IReadOnlyList<InventoryReservationSnapshot>>();

    public Task<int> CountPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    ) => Unsupported<int>();

    public Task<int> CountActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    ) => Unsupported<int>();

    private static Task<T> Unsupported<T>() =>
        Task.FromException<T>(
            new NotSupportedException("This query fake supports aggregate reads only.")
        );
}

internal sealed class CanonicalHierarchyRepositoryFake(IReadOnlyList<CanonicalHierarchyNode> nodes)
    : ICanonicalHierarchyRepository
{
    public List<(IReadOnlyCollection<string> Kinds, CancellationToken Token)> Calls { get; } = [];
    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<CanonicalHierarchyNode>> ListNodesAsync(
        IReadOnlyCollection<string> ingredientKinds,
        CancellationToken cancellationToken = default
    )
    {
        Calls.Add((ingredientKinds, cancellationToken));
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<CanonicalHierarchyNode>>(Failure);
        }

        return Task.FromResult(nodes);
    }
}
