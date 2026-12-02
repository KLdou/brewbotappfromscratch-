using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Receipts;

public sealed class InventoryReceiptCommands : IInventoryReceiptCommands
{
    private const int maxIdempotencyKeyBytes = 256;

    private static readonly Dictionary<string, string> allowedIngredientKinds = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Malt"] = "Malt",
        ["Hop"] = "Hop",
        ["Yeast"] = "Yeast",
        ["WaterAddition"] = "WaterAddition",
        ["Adjunct"] = "Adjunct",
        ["FiningOrProcessingAid"] = "FiningOrProcessingAid",
        ["Other"] = "Other",
    };

    private readonly IInventoryReceiptRepository repository;
    private readonly IApplicationActorContext actorContext;

    public InventoryReceiptCommands(
        IInventoryReceiptRepository repository,
        IApplicationActorContext actorContext
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        RecordInventoryReceiptCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(
                    new CommandError(CommandFailureKind.AuthenticationRequired)
                )
            );
        }

        if (command is null)
        {
            return Task.FromResult(Failure(CommandFailureKind.InvalidRequest, nameof(command)));
        }

        if (
            string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || command.IdempotencyKey.Contains('\0')
        )
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryReceiptCommand.IdempotencyKey)
                )
            );
        }

        var trimmedIdempotencyKey = command.IdempotencyKey.Trim();
        if (Encoding.UTF8.GetByteCount(trimmedIdempotencyKey) > maxIdempotencyKeyBytes)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryReceiptCommand.IdempotencyKey)
                )
            );
        }

        if (string.IsNullOrWhiteSpace(command.OriginalName) || command.OriginalName.Contains('\0'))
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryReceiptCommand.OriginalName)
                )
            );
        }

        var trimmedOriginalName = command.OriginalName.Trim();

        if (
            !InventoryReceiptQuantity.TryNormalize(
                command.Amount,
                command.Unit,
                out var receivedAmount,
                out var canonicalUnit,
                out var quantityError
            )
        )
        {
            return Task.FromResult(
                CommandResult<RecordInventoryReceiptResult>.Failure(quantityError!)
            );
        }

        if (command.CanonicalIngredientId == Guid.Empty)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryReceiptCommand.CanonicalIngredientId)
                )
            );
        }

        string? callerIngredientKind = null;
        if (!string.IsNullOrWhiteSpace(command.IngredientKind))
        {
            if (
                !allowedIngredientKinds.TryGetValue(
                    command.IngredientKind.Trim(),
                    out callerIngredientKind
                )
            )
            {
                return Task.FromResult(
                    Failure(
                        CommandFailureKind.InvalidRequest,
                        nameof(RecordInventoryReceiptCommand.IngredientKind)
                    )
                );
            }
        }

        var requestHash = InventoryReceiptRequestHash.Compute(
            trimmedOriginalName,
            receivedAmount,
            canonicalUnit,
            command.CanonicalIngredientId,
            callerIngredientKind,
            command.PurchasedOn
        );

        var prepared = new PreparedInventoryReceipt(
            trimmedIdempotencyKey,
            requestHash,
            trimmedOriginalName,
            receivedAmount,
            canonicalUnit,
            command.CanonicalIngredientId,
            callerIngredientKind,
            command.PurchasedOn
        );

        return this.repository.RecordReceiptAsync(ownerId, prepared, cancellationToken);
    }

    private static CommandResult<RecordInventoryReceiptResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<RecordInventoryReceiptResult>.Failure(new CommandError(kind, field));
}
