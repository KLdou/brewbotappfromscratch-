using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;

namespace BrewBotApp.Application.Tests.Communication.Tools.Inventory;

internal sealed class StubActorContext : IApplicationActorContext
{
    public StubActorContext(Guid userId, bool canMutateDomain)
    {
        this.UserId = userId;
        this.CanMutateDomain = canMutateDomain;
    }

    public Guid UserId { get; }

    public bool CanMutateDomain { get; }
}

internal sealed class RecordingInventoryQueries : IInventoryQueries
{
    private readonly List<(InventoryDetailedQuery Query, CancellationToken Token)> detailedCalls =
    [];

    public Func<
        InventoryDetailedQuery,
        CancellationToken,
        Task<QueryResult<InventoryDetailedPage>>
    >? DetailedHandler { get; set; }

    public IReadOnlyList<(InventoryDetailedQuery Query, CancellationToken Token)> DetailedCalls =>
        this.detailedCalls;

    public int CommonCallCount { get; private set; }

    public Task<QueryResult<InventoryCommonPage>> GetCommonAsync(
        InventoryCommonQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CommonCallCount++;
        throw new InvalidOperationException("GetCommonAsync should not be called by the adapter.");
    }

    public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
        InventoryDetailedQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.detailedCalls.Add((query, cancellationToken));
        if (this.DetailedHandler is null)
        {
            throw new InvalidOperationException("DetailedHandler was not configured.");
        }

        return this.DetailedHandler(query, cancellationToken);
    }
}

internal sealed class RecordingInventoryPackageQueries : IInventoryPackageQueries
{
    private readonly List<(
        InventoryPackageHistoryQuery Query,
        CancellationToken Token
    )> historyCalls = [];

    public Func<
        InventoryPackageHistoryQuery,
        CancellationToken,
        Task<QueryResult<InventoryPackageHistoryPage>>
    >? HistoryHandler { get; set; }

    public IReadOnlyList<(
        InventoryPackageHistoryQuery Query,
        CancellationToken Token
    )> HistoryCalls => this.historyCalls;

    public int ListPackagesCallCount { get; private set; }

    public int GetPackageCallCount { get; private set; }

    public Task<QueryResult<InventoryPackagePage>> ListPackagesAsync(
        InventoryPackageFilter query,
        CancellationToken cancellationToken = default
    )
    {
        this.ListPackagesCallCount++;
        throw new InvalidOperationException(
            "ListPackagesAsync should not be called by the adapter."
        );
    }

    public Task<QueryResult<InventoryPackageDetails>> GetPackageAsync(
        InventoryPackageQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.GetPackageCallCount++;
        throw new InvalidOperationException("GetPackageAsync should not be called by the adapter.");
    }

    public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.historyCalls.Add((query, cancellationToken));
        if (this.HistoryHandler is null)
        {
            throw new InvalidOperationException("HistoryHandler was not configured.");
        }

        return this.HistoryHandler(query, cancellationToken);
    }
}

internal sealed class RecordingInventoryReceiptCommands : IInventoryReceiptCommands
{
    private readonly List<(
        RecordInventoryReceiptCommand Command,
        CancellationToken Token
    )> receiptCalls = [];

    public Func<
        RecordInventoryReceiptCommand,
        CancellationToken,
        Task<CommandResult<RecordInventoryReceiptResult>>
    >? ReceiptHandler { get; set; }

    public IReadOnlyList<(
        RecordInventoryReceiptCommand Command,
        CancellationToken Token
    )> ReceiptCalls => this.receiptCalls;

    public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        RecordInventoryReceiptCommand command,
        CancellationToken cancellationToken = default
    )
    {
        this.receiptCalls.Add((command, cancellationToken));
        if (this.ReceiptHandler is null)
        {
            throw new InvalidOperationException("ReceiptHandler was not configured.");
        }

        return this.ReceiptHandler(command, cancellationToken);
    }
}
