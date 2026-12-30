using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;

namespace BrewBotApp.Application.Communication.Tools.Inventory;

public sealed class InventoryToolAdapter : IInventoryToolAdapter
{
    private readonly IInventoryQueries inventoryQueries;
    private readonly IInventoryPackageQueries inventoryPackageQueries;
    private readonly IInventoryReceiptCommands inventoryReceiptCommands;
    private readonly IApplicationActorContext actorContext;

    public InventoryToolAdapter(
        IInventoryQueries inventoryQueries,
        IInventoryPackageQueries inventoryPackageQueries,
        IInventoryReceiptCommands inventoryReceiptCommands,
        IApplicationActorContext actorContext
    )
    {
        this.inventoryQueries =
            inventoryQueries ?? throw new ArgumentNullException(nameof(inventoryQueries));
        this.inventoryPackageQueries =
            inventoryPackageQueries
            ?? throw new ArgumentNullException(nameof(inventoryPackageQueries));
        this.inventoryReceiptCommands =
            inventoryReceiptCommands
            ?? throw new ArgumentNullException(nameof(inventoryReceiptCommands));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
        InventoryDetailedQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (this.actorContext.UserId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<InventoryDetailedPage>.Failure(
                    new QueryError(QueryFailureKind.AuthenticationRequired)
                )
            );
        }

        if (query is null)
        {
            return Task.FromResult(
                QueryResult<InventoryDetailedPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, nameof(query))
                )
            );
        }

        return this.inventoryQueries.GetDetailedAsync(query, cancellationToken);
    }

    public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
        InventoryPackageHistoryQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (this.actorContext.UserId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<InventoryPackageHistoryPage>.Failure(
                    new QueryError(QueryFailureKind.AuthenticationRequired)
                )
            );
        }

        if (query is null)
        {
            return Task.FromResult(
                QueryResult<InventoryPackageHistoryPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, nameof(query))
                )
            );
        }

        return this.inventoryPackageQueries.ListPackageHistoryAsync(query, cancellationToken);
    }

    public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (this.actorContext.UserId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(
                    new CommandError(CommandFailureKind.AuthenticationRequired)
                )
            );
        }

        if (!this.actorContext.CanMutateDomain)
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(
                    new CommandError(CommandFailureKind.PermissionDenied)
                )
            );
        }

        if (arguments is null)
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, nameof(arguments))
                )
            );
        }

        if (!IsValidIdempotencyKey(idempotencyKey))
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        nameof(RecordInventoryReceiptCommand.IdempotencyKey)
                    )
                )
            );
        }

        var command = new RecordInventoryReceiptCommand(
            IdempotencyKey: idempotencyKey,
            OriginalName: arguments.OriginalName,
            Amount: arguments.Amount,
            Unit: arguments.Unit,
            CanonicalIngredientId: arguments.CanonicalIngredientId,
            IngredientKind: arguments.IngredientKind,
            PurchasedOn: arguments.PurchasedOn
        );

        return this.inventoryReceiptCommands.RecordReceiptAsync(command, cancellationToken);
    }

    private static bool IsValidIdempotencyKey(string? idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return false;
        }

        if (idempotencyKey.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        return Encoding.UTF8.GetByteCount(idempotencyKey.AsSpan().Trim()) <= 256;
    }
}
