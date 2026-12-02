using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class InventoryReceiptRepository : IInventoryReceiptRepository
{
    private const string operationKind = "RecordInventoryReceipt";
    private const string operationStatusCommitted = "Committed";
    private const string receiptTransactionKind = "Receipt";
    private const string receiptTransactionReason = "Standalone inventory receipt";
    private const string packageStateUnknown = "Unknown";
    private const string auditEntityKind = "InventoryItem";
    private const string auditActionRecorded = "InventoryReceiptRecorded";
    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public InventoryReceiptRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        Guid ownerId,
        PreparedInventoryReceipt receipt,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(receipt);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        var lockKey = ComputeAdvisoryLockKey(ownerId, receipt.IdempotencyKey);
        await this.dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_catalog.pg_advisory_xact_lock({lockKey})",
            cancellationToken
        );

        var existingOperation = await this
            .unitOfWork.GetTable<DomainOperationRow>()
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == receipt.IdempotencyKey)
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
            if (
                !string.Equals(
                    existingOperation.Status,
                    operationStatusCommitted,
                    StringComparison.Ordinal
                )
                || !string.Equals(existingOperation.Kind, operationKind, StringComparison.Ordinal)
                || !string.Equals(
                    existingOperation.RequestHash,
                    receipt.RequestHash,
                    StringComparison.Ordinal
                )
            )
            {
                return Failure(
                    CommandFailureKind.Conflict,
                    nameof(PreparedInventoryReceipt.IdempotencyKey)
                );
            }

            if (existingOperation.CommittedAt is null)
            {
                return Failure(
                    CommandFailureKind.InvalidData,
                    nameof(PreparedInventoryReceipt.IdempotencyKey)
                );
            }

            var replayedRows = await (
                from tx in this.unitOfWork.GetTable<InventoryTransactionRow>().AsNoTracking()
                join item in this.unitOfWork.GetTable<InventoryItemRow>().AsNoTracking()
                    on new { tx.UserId, Id = tx.InventoryItemId } equals new
                    {
                        item.UserId,
                        item.Id,
                    }
                where
                    tx.UserId == ownerId
                    && tx.OperationId == existingOperation.Id
                    && tx.LineNumber == 0
                    && tx.Kind == receiptTransactionKind
                select new
                {
                    tx.Id,
                    tx.InventoryItemId,
                    tx.AmountDelta,
                    item.InitialUnit,
                }
            ).ToListAsync(cancellationToken);

            if (replayedRows.Count != 1 || replayedRows[0].AmountDelta <= 0m)
            {
                return Failure(
                    CommandFailureKind.InvalidData,
                    nameof(PreparedInventoryReceipt.IdempotencyKey)
                );
            }

            var replayed = replayedRows[0];
            return CommandResult<RecordInventoryReceiptResult>.Success(
                new RecordInventoryReceiptResult(
                    existingOperation.Id,
                    replayed.InventoryItemId,
                    replayed.Id,
                    replayed.AmountDelta,
                    replayed.InitialUnit,
                    existingOperation.CommittedAt.Value,
                    true
                )
            );
        }

        var resolvedKind = receipt.IngredientKind;
        if (receipt.CanonicalIngredientId is Guid canonicalId)
        {
            var canonicalKind = await this
                .unitOfWork.GetTable<CanonicalIngredientRow>()
                .AsNoTracking()
                .Where(c => c.Id == canonicalId && c.IsActive)
                .Select(c => c.Kind)
                .SingleOrDefaultAsync(cancellationToken);

            if (canonicalKind is null)
            {
                return Failure(
                    CommandFailureKind.NotFound,
                    nameof(PreparedInventoryReceipt.CanonicalIngredientId)
                );
            }

            resolvedKind ??= canonicalKind;
        }

        var utcNow = this.timeProvider.GetUtcNow().ToUniversalTime();
        var truncatedTicks = utcNow.UtcTicks - (utcNow.UtcTicks % 10L);
        var committedAt = new DateTimeOffset(truncatedTicks, TimeSpan.Zero);

        var operationId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        var auditId = Guid.NewGuid();

        this.unitOfWork.Add(
            new DomainOperationRow
            {
                Id = operationId,
                UserId = ownerId,
                Kind = operationKind,
                IdempotencyKey = receipt.IdempotencyKey,
                RequestHash = receipt.RequestHash,
                Status = operationStatusCommitted,
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            }
        );

        this.unitOfWork.Add(
            new InventoryItemRow
            {
                Id = itemId,
                UserId = ownerId,
                CanonicalIngredientId = receipt.CanonicalIngredientId,
                OriginalName = receipt.OriginalName,
                IngredientKind = resolvedKind,
                InitialAmount = receipt.ReceivedAmount,
                InitialUnit = receipt.Unit,
                CurrentAmount = receipt.ReceivedAmount,
                PackageState = packageStateUnknown,
                PurchasedOn = receipt.PurchasedOn,
                ArchivedAt = null,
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
                InventoryItemId = itemId,
                OperationId = operationId,
                LineNumber = 0,
                Kind = receiptTransactionKind,
                AmountDelta = receipt.ReceivedAmount,
                CorrectionOfId = null,
                OccurredAt = null,
                Reason = receiptTransactionReason,
                CreatedAt = committedAt,
            }
        );

        this.unitOfWork.Add(
            new DomainAuditRow
            {
                Id = auditId,
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = itemId,
                Action = auditActionRecorded,
                Details = null,
                CreatedAt = committedAt,
            }
        );

        try
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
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
                nameof(PreparedInventoryReceipt.IdempotencyKey)
            );
        }

        return CommandResult<RecordInventoryReceiptResult>.Success(
            new RecordInventoryReceiptResult(
                operationId,
                itemId,
                transactionId,
                receipt.ReceivedAmount,
                receipt.Unit,
                committedAt,
                false
            )
        );
    }

    private static long ComputeAdvisoryLockKey(Guid ownerId, string idempotencyKey)
    {
        var lockInput = $"brewbot:inv-receipt:v1:{ownerId:N}:{idempotencyKey}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(lockInput));
        return BinaryPrimitives.ReadInt64BigEndian(hash.AsSpan(0, 8));
    }

    private static CommandResult<RecordInventoryReceiptResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<RecordInventoryReceiptResult>.Failure(new CommandError(kind, field));
}
