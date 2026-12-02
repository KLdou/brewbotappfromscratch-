using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Receipts;

namespace BrewBotApp.Application.Inventory.Balances;

public sealed class InventoryBalanceCommands : IInventoryBalanceCommands
{
    private const int maxIdempotencyKeyBytes = 256;
    private const string defaultReason = "Manual balance correction";

    private readonly IInventoryBalanceRepository repository;
    private readonly IApplicationActorContext actorContext;

    public InventoryBalanceCommands(
        IInventoryBalanceRepository repository,
        IApplicationActorContext actorContext
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public Task<CommandResult<CorrectInventoryPackageBalanceResult>> CorrectPackageBalanceAsync(
        CorrectInventoryPackageBalanceCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<CorrectInventoryPackageBalanceResult>.Failure(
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
                    nameof(CorrectInventoryPackageBalanceCommand.IdempotencyKey)
                )
            );
        }

        var trimmedIdempotencyKey = command.IdempotencyKey.Trim();
        if (Encoding.UTF8.GetByteCount(trimmedIdempotencyKey) > maxIdempotencyKeyBytes)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(CorrectInventoryPackageBalanceCommand.IdempotencyKey)
                )
            );
        }

        if (command.PackageId == Guid.Empty)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(CorrectInventoryPackageBalanceCommand.PackageId)
                )
            );
        }

        if (
            !InventoryReceiptQuantity.TryNormalize(
                command.RemainingAmount,
                command.Unit,
                allowZero: true,
                amountFieldName: nameof(CorrectInventoryPackageBalanceCommand.RemainingAmount),
                out var remainingAmount,
                out var canonicalUnit,
                out var quantityError
            )
        )
        {
            return Task.FromResult(
                CommandResult<CorrectInventoryPackageBalanceResult>.Failure(quantityError!)
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(CorrectInventoryPackageBalanceCommand.ExpectedConcurrencyVersion)
                )
            );
        }

        if (command.Reason is not null && command.Reason.Contains('\0'))
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(CorrectInventoryPackageBalanceCommand.Reason)
                )
            );
        }

        var normalizedReason = string.IsNullOrWhiteSpace(command.Reason)
            ? defaultReason
            : command.Reason.Trim();

        DateTimeOffset? normalizedOccurredAt = null;
        if (command.OccurredAt is { } occurredAt)
        {
            var utc = occurredAt.ToUniversalTime();
            var truncatedTicks = utc.UtcTicks - (utc.UtcTicks % 10L);
            normalizedOccurredAt = new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
        }

        var requestHash = InventoryBalanceRequestHash.Compute(
            command.PackageId,
            remainingAmount,
            canonicalUnit,
            command.ExpectedConcurrencyVersion,
            normalizedReason,
            normalizedOccurredAt
        );

        var prepared = new PreparedInventoryBalanceCorrection(
            trimmedIdempotencyKey,
            requestHash,
            command.PackageId,
            remainingAmount,
            canonicalUnit,
            command.ExpectedConcurrencyVersion,
            normalizedReason,
            normalizedOccurredAt
        );

        return this.repository.CorrectPackageBalanceAsync(ownerId, prepared, cancellationToken);
    }

    private static CommandResult<CorrectInventoryPackageBalanceResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<CorrectInventoryPackageBalanceResult>.Failure(new CommandError(kind, field));
}
