using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Waste;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryWasteRepository : IInventoryWasteRepository
{
    private const string operationKind = "RecordInventoryWaste";
    private const string operationStatusCommitted = "Committed";
    private const string wasteTransactionKind = "Waste";
    private const string auditEntityKind = "InventoryItem";
    private const string auditActionWasteRecorded = "InventoryWasteRecorded";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";
    private const decimal maxNumeric18Scale6 = 999999999999.999999m;

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public InventoryWasteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<RecordInventoryWasteResult>> RecordWasteAsync(
        Guid ownerId,
        PreparedInventoryWaste waste,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(waste);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            waste.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await this
            .unitOfWork.GetTable<DomainOperationRow>()
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == waste.IdempotencyKey)
            .Select(op => new
            {
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.CommittedAt,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (existingOperation is not null)
        {
            var replayResult = await ReplayExistingOperationAsync(
                ownerId,
                waste,
                existingOperation.Id,
                existingOperation.Kind,
                existingOperation.RequestHash,
                existingOperation.Status,
                existingOperation.CommittedAt,
                cancellationToken
            );
            if (replayResult.IsSuccess)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
            }

            return replayResult;
        }

        await InventoryWriteLocks.AcquireOwnerStockLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var package = await this
            .unitOfWork.GetTable<InventoryItemRow>()
            .SingleOrDefaultAsync(
                item => item.UserId == ownerId && item.Id == waste.PackageId,
                cancellationToken
            );

        if (package is null)
        {
            return Failure(CommandFailureKind.NotFound, nameof(PreparedInventoryWaste.PackageId));
        }

        if (package.ArchivedAt is not null)
        {
            return Failure(CommandFailureKind.Conflict, nameof(PreparedInventoryWaste.PackageId));
        }

        if (!string.Equals(package.InitialUnit, waste.Unit, StringComparison.Ordinal))
        {
            return Failure(CommandFailureKind.InvalidRequest, nameof(PreparedInventoryWaste.Unit));
        }

        if (
            package.ConcurrencyVersion == long.MaxValue
            || package.ConcurrencyVersion != waste.ExpectedConcurrencyVersion
        )
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryWaste.ExpectedConcurrencyVersion)
            );
        }

        var previousAmount = package.CurrentAmount;
        var observedConcurrencyVersion = package.ConcurrencyVersion;
        if (
            !InventoryWasteDecision.TryCheckPhysicalStock(
                previousAmount,
                waste.Amount,
                out var remainingAmount,
                out var missingPhysicalAmount
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<RecordInventoryWasteResult>.Success(
                new RecordInventoryWasteResult(
                    RecordInventoryWasteStatus.InsufficientPhysicalStock,
                    null,
                    package.Id,
                    null,
                    previousAmount,
                    waste.Amount,
                    null,
                    null,
                    package.InitialUnit,
                    observedConcurrencyVersion,
                    null,
                    false,
                    missingPhysicalAmount,
                    []
                )
            );
        }

        var shortfalls = await InventoryReservationShortfalls.ComputeAsync(
            this.unitOfWork,
            ownerId,
            package,
            previousAmount,
            remainingAmount,
            cancellationToken
        );

        if (
            InventoryWasteDecision.DecidePostPhysicalStatus(waste.Intent, shortfalls)
            == RecordInventoryWasteStatus.ConfirmationRequired
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<RecordInventoryWasteResult>.Success(
                new RecordInventoryWasteResult(
                    RecordInventoryWasteStatus.ConfirmationRequired,
                    null,
                    package.Id,
                    null,
                    previousAmount,
                    waste.Amount,
                    null,
                    null,
                    package.InitialUnit,
                    observedConcurrencyVersion,
                    null,
                    false,
                    null,
                    shortfalls
                )
            );
        }

        var deltaAmount = -waste.Amount;
        var resultingConcurrencyVersion = observedConcurrencyVersion + 1L;
        var utcNow = this.timeProvider.GetUtcNow().ToUniversalTime();
        var truncatedTicks = utcNow.UtcTicks - (utcNow.UtcTicks % 10L);
        var committedAt = new DateTimeOffset(truncatedTicks, TimeSpan.Zero);

        var operationId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var auditId = Guid.NewGuid();

        package.CurrentAmount = remainingAmount;

        this.unitOfWork.Add(
            new DomainOperationRow
            {
                Id = operationId,
                UserId = ownerId,
                Kind = operationKind,
                IdempotencyKey = waste.IdempotencyKey,
                RequestHash = waste.RequestHash,
                Status = operationStatusCommitted,
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            }
        );

        this.unitOfWork.Add(
            new InventoryTransactionRow
            {
                Id = transactionId,
                UserId = ownerId,
                InventoryItemId = package.Id,
                OperationId = operationId,
                LineNumber = 0,
                Kind = wasteTransactionKind,
                AmountDelta = deltaAmount,
                CorrectionOfId = null,
                OccurredAt = waste.OccurredAt,
                Reason = waste.Reason,
                CreatedAt = committedAt,
            }
        );

        using var auditDetails = InventoryWasteAuditSnapshot.Serialize(
            previousAmount,
            remainingAmount,
            shortfalls
        );
        this.unitOfWork.Add(
            new DomainAuditRow
            {
                Id = auditId,
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = package.Id,
                Action = auditActionWasteRecorded,
                Details = auditDetails,
                CreatedAt = committedAt,
            }
        );

        try
        {
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryWaste.ExpectedConcurrencyVersion)
            );
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: idempotencyUniqueConstraint
                    }
            )
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryWaste.IdempotencyKey)
            );
        }

        return CommandResult<RecordInventoryWasteResult>.Success(
            new RecordInventoryWasteResult(
                RecordInventoryWasteStatus.Committed,
                operationId,
                package.Id,
                transactionId,
                previousAmount,
                waste.Amount,
                remainingAmount,
                deltaAmount,
                package.InitialUnit,
                resultingConcurrencyVersion,
                committedAt,
                false,
                null,
                shortfalls
            )
        );
    }

    private async Task<CommandResult<RecordInventoryWasteResult>> ReplayExistingOperationAsync(
        Guid ownerId,
        PreparedInventoryWaste waste,
        Guid operationId,
        string kind,
        string requestHash,
        string status,
        DateTimeOffset? committedAt,
        CancellationToken cancellationToken
    )
    {
        if (
            !string.Equals(status, operationStatusCommitted, StringComparison.Ordinal)
            || !string.Equals(kind, operationKind, StringComparison.Ordinal)
            || !string.Equals(requestHash, waste.RequestHash, StringComparison.Ordinal)
        )
        {
            return Failure(
                CommandFailureKind.Conflict,
                nameof(PreparedInventoryWaste.IdempotencyKey)
            );
        }

        if (committedAt is null || waste.ExpectedConcurrencyVersion == long.MaxValue)
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryWaste.IdempotencyKey)
            );
        }

        var replayedRows = await (
            from tx in this.unitOfWork.GetTable<InventoryTransactionRow>().AsNoTracking()
            join item in this.unitOfWork.GetTable<InventoryItemRow>().AsNoTracking()
                on new { tx.UserId, Id = tx.InventoryItemId } equals new { item.UserId, item.Id }
            where tx.UserId == ownerId && tx.OperationId == operationId
            select new
            {
                tx.Id,
                tx.LineNumber,
                tx.Kind,
                tx.InventoryItemId,
                tx.AmountDelta,
                item.InitialUnit,
            }
        ).ToListAsync(cancellationToken);

        if (replayedRows.Count != 1)
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryWaste.IdempotencyKey)
            );
        }

        var replayed = replayedRows[0];
        if (
            replayed.LineNumber != 0
            || !string.Equals(replayed.Kind, wasteTransactionKind, StringComparison.Ordinal)
            || replayed.InventoryItemId != waste.PackageId
            || replayed.AmountDelta != -waste.Amount
            || !string.Equals(replayed.InitialUnit, waste.Unit, StringComparison.Ordinal)
            || decimal.Round(replayed.AmountDelta, 6) != replayed.AmountDelta
            || (
                string.Equals(replayed.InitialUnit, "each", StringComparison.Ordinal)
                && decimal.Truncate(replayed.AmountDelta) != replayed.AmountDelta
            )
        )
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryWaste.IdempotencyKey)
            );
        }

        var auditRows = await this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.EntityId == waste.PackageId
                && a.Action == auditActionWasteRecorded
            )
            .Select(a => a.Details)
            .ToListAsync(cancellationToken);

        decimal previousAmount;
        decimal remainingAmount;
        IReadOnlyList<InventoryBalanceShortfall> shortfalls;
        try
        {
            if (
                auditRows.Count != 1
                || !InventoryWasteAuditSnapshot.TryParse(
                    auditRows[0],
                    out previousAmount,
                    out remainingAmount,
                    out shortfalls
                )
            )
            {
                return Failure(
                    CommandFailureKind.InvalidData,
                    nameof(PreparedInventoryWaste.IdempotencyKey)
                );
            }
        }
        finally
        {
            foreach (var document in auditRows)
            {
                document?.Dispose();
            }
        }

        if (
            !AreAuditQuantitiesValid(
                previousAmount,
                remainingAmount,
                replayed.AmountDelta,
                replayed.InitialUnit
            )
        )
        {
            return Failure(
                CommandFailureKind.InvalidData,
                nameof(PreparedInventoryWaste.IdempotencyKey)
            );
        }

        return CommandResult<RecordInventoryWasteResult>.Success(
            new RecordInventoryWasteResult(
                RecordInventoryWasteStatus.Committed,
                operationId,
                waste.PackageId,
                replayed.Id,
                previousAmount,
                waste.Amount,
                remainingAmount,
                replayed.AmountDelta,
                replayed.InitialUnit,
                waste.ExpectedConcurrencyVersion + 1L,
                committedAt.Value,
                true,
                null,
                shortfalls
            )
        );
    }

    private static bool AreAuditQuantitiesValid(
        decimal previousAmount,
        decimal remainingAmount,
        decimal amountDelta,
        string unit
    )
    {
        if (
            previousAmount <= 0m
            || previousAmount > maxNumeric18Scale6
            || remainingAmount < 0m
            || remainingAmount > maxNumeric18Scale6
            || decimal.Round(previousAmount, 6) != previousAmount
            || decimal.Round(remainingAmount, 6) != remainingAmount
        )
        {
            return false;
        }

        if (
            string.Equals(unit, "each", StringComparison.Ordinal)
            && (
                decimal.Truncate(previousAmount) != previousAmount
                || decimal.Truncate(remainingAmount) != remainingAmount
            )
        )
        {
            return false;
        }

        try
        {
            return checked(previousAmount + amountDelta) == remainingAmount;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static CommandResult<RecordInventoryWasteResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<RecordInventoryWasteResult>.Failure(new CommandError(kind, field));
}
