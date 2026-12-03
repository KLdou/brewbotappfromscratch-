using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Receipts;

namespace BrewBotApp.Application.Inventory.Waste;

public sealed class InventoryWasteCommands : IInventoryWasteCommands
{
    private const int maxIdempotencyKeyBytes = 256;

    private readonly IInventoryWasteRepository repository;
    private readonly IApplicationActorContext actorContext;

    public InventoryWasteCommands(
        IInventoryWasteRepository repository,
        IApplicationActorContext actorContext
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public Task<CommandResult<RecordInventoryWasteResult>> RecordWasteAsync(
        RecordInventoryWasteCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<RecordInventoryWasteResult>.Failure(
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
                    nameof(RecordInventoryWasteCommand.IdempotencyKey)
                )
            );
        }

        var trimmedIdempotencyKey = command.IdempotencyKey.Trim();
        if (Encoding.UTF8.GetByteCount(trimmedIdempotencyKey) > maxIdempotencyKeyBytes)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryWasteCommand.IdempotencyKey)
                )
            );
        }

        if (command.PackageId == Guid.Empty)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryWasteCommand.PackageId)
                )
            );
        }

        if (
            !InventoryReceiptQuantity.TryNormalize(
                command.Amount,
                command.Unit,
                allowZero: false,
                amountFieldName: nameof(RecordInventoryWasteCommand.Amount),
                out var normalizedAmount,
                out var canonicalUnit,
                out var quantityError
            )
        )
        {
            return Task.FromResult(
                CommandResult<RecordInventoryWasteResult>.Failure(quantityError!)
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryWasteCommand.ExpectedConcurrencyVersion)
                )
            );
        }

        if (
            command.Intent
            is not (InventoryWasteIntent.Requested or InventoryWasteIntent.AlreadyDiscarded)
        )
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryWasteCommand.Intent)
                )
            );
        }

        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Contains('\0'))
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(RecordInventoryWasteCommand.Reason)
                )
            );
        }

        var normalizedReason = command.Reason.Trim();

        DateTimeOffset? normalizedOccurredAt = null;
        if (command.OccurredAt is { } occurredAt)
        {
            var utc = occurredAt.ToUniversalTime();
            var truncatedTicks = utc.UtcTicks - (utc.UtcTicks % 10L);
            normalizedOccurredAt = new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
        }

        var requestHash = InventoryWasteRequestHash.Compute(
            command.PackageId,
            normalizedAmount,
            canonicalUnit,
            command.ExpectedConcurrencyVersion,
            command.Intent,
            normalizedReason,
            normalizedOccurredAt
        );

        var prepared = new PreparedInventoryWaste(
            trimmedIdempotencyKey,
            requestHash,
            command.PackageId,
            normalizedAmount,
            canonicalUnit,
            command.ExpectedConcurrencyVersion,
            command.Intent,
            normalizedReason,
            normalizedOccurredAt
        );

        return this.repository.RecordWasteAsync(ownerId, prepared, cancellationToken);
    }

    private static CommandResult<RecordInventoryWasteResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<RecordInventoryWasteResult>.Failure(new CommandError(kind, field));
}
