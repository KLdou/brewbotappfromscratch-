using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Tests.Inventory;

internal sealed class InventoryReadRepositoryFake : IInventoryRepository
{
    public List<string> CallOrder { get; } = [];

    public List<(
        Guid OwnerId,
        InventoryPackageFilter Filter,
        CancellationToken Token
    )> PackageListCalls { get; } = [];

    public List<(
        Guid OwnerId,
        InventoryPackageFilter Filter,
        CancellationToken Token
    )> PackageCountCalls { get; } = [];

    public List<(
        Guid OwnerId,
        Guid PackageId,
        bool IncludeArchived,
        CancellationToken Token
    )> PackageGetCalls { get; } = [];

    public List<(
        Guid OwnerId,
        InventoryPackageHistoryQuery Query,
        CancellationToken Token
    )> PackageHistoryCalls { get; } = [];

    public List<(
        Guid OwnerId,
        InventoryReservationFilter Filter,
        CancellationToken Token
    )> ReservationListCalls { get; } = [];

    public List<(
        Guid OwnerId,
        InventoryReservationFilter Filter,
        CancellationToken Token
    )> ReservationCountCalls { get; } = [];

    public int PackageCount { get; set; }
    public IReadOnlyList<InventoryPackageSummary> Packages { get; set; } = [];
    public InventoryPackageDetails? PackageDetails { get; set; }
    public InventoryPackageHistoryPage? PackageHistory { get; set; }

    public int ReservationCount { get; set; }
    public IReadOnlyList<InventoryReservationSnapshot> Reservations { get; set; } = [];

    public Exception? PackageCountFailure { get; set; }
    public Exception? PackageListFailure { get; set; }
    public Exception? PackageGetFailure { get; set; }
    public Exception? PackageHistoryFailure { get; set; }
    public Exception? ReservationCountFailure { get; set; }
    public Exception? ReservationListFailure { get; set; }
    public Func<InventoryPackageFilter, Task<int>>? OnCountPackages { get; set; }
    public Func<
        InventoryPackageHistoryQuery,
        Task<InventoryPackageHistoryPage?>
    >? OnGetPackageHistory { get; set; }
    public Func<InventoryReservationFilter, Task<int>>? OnCountReservations { get; set; }

    public Task<IReadOnlyList<InventoryIngredientBalance>> ListIngredientBalancesAsync(
        Guid ownerId,
        InventoryBalanceFilter filter,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromException<IReadOnlyList<InventoryIngredientBalance>>(
            new NotSupportedException(
                "This query fake supports package and reservation reads only."
            )
        );

    public Task<int> CountPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add(nameof(CountPackagesAsync));
        this.PackageCountCalls.Add((ownerId, filter, cancellationToken));
        if (this.PackageCountFailure is not null)
        {
            return Task.FromException<int>(this.PackageCountFailure);
        }

        if (this.OnCountPackages is not null)
        {
            return this.OnCountPackages(filter);
        }

        return Task.FromResult(this.PackageCount);
    }

    public Task<IReadOnlyList<InventoryPackageSummary>> ListPackagesAsync(
        Guid ownerId,
        InventoryPackageFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add(nameof(ListPackagesAsync));
        this.PackageListCalls.Add((ownerId, filter, cancellationToken));
        if (this.PackageListFailure is not null)
        {
            return Task.FromException<IReadOnlyList<InventoryPackageSummary>>(
                this.PackageListFailure
            );
        }

        return Task.FromResult(this.Packages);
    }

    public Task<InventoryPackageDetails?> GetPackageAsync(
        Guid ownerId,
        Guid packageId,
        bool includeArchived = false,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add(nameof(GetPackageAsync));
        this.PackageGetCalls.Add((ownerId, packageId, includeArchived, cancellationToken));
        if (this.PackageGetFailure is not null)
        {
            return Task.FromException<InventoryPackageDetails?>(this.PackageGetFailure);
        }

        return Task.FromResult(this.PackageDetails);
    }

    public Task<InventoryPackageHistoryPage?> GetPackageHistoryAsync(
        Guid ownerId,
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add(nameof(GetPackageHistoryAsync));
        this.PackageHistoryCalls.Add((ownerId, query, cancellationToken));
        if (this.PackageHistoryFailure is not null)
        {
            return Task.FromException<InventoryPackageHistoryPage?>(this.PackageHistoryFailure);
        }

        if (this.OnGetPackageHistory is not null)
        {
            return this.OnGetPackageHistory(query);
        }

        return Task.FromResult(this.PackageHistory);
    }

    public Task<int> CountActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add(nameof(CountActiveReservationsAsync));
        this.ReservationCountCalls.Add((ownerId, filter, cancellationToken));
        if (this.ReservationCountFailure is not null)
        {
            return Task.FromException<int>(this.ReservationCountFailure);
        }

        if (this.OnCountReservations is not null)
        {
            return this.OnCountReservations(filter);
        }

        return Task.FromResult(this.ReservationCount);
    }

    public Task<IReadOnlyList<InventoryReservationSnapshot>> ListActiveReservationsAsync(
        Guid ownerId,
        InventoryReservationFilter filter,
        CancellationToken cancellationToken = default
    )
    {
        this.CallOrder.Add(nameof(ListActiveReservationsAsync));
        this.ReservationListCalls.Add((ownerId, filter, cancellationToken));
        if (this.ReservationListFailure is not null)
        {
            return Task.FromException<IReadOnlyList<InventoryReservationSnapshot>>(
                this.ReservationListFailure
            );
        }

        return Task.FromResult(this.Reservations);
    }
}
