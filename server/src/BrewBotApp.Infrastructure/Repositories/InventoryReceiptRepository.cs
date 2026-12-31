using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Telegram;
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
    private readonly TelegramReceiptPreparationFence? telegramFence;
    private readonly ITelegramIdentityResolver? identityResolver;

    public InventoryReceiptRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
        : this(unitOfWork, dbContext, timeProvider, telegramFence: null, identityResolver: null) { }

    private InventoryReceiptRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider,
        TelegramReceiptPreparationFence? telegramFence,
        ITelegramIdentityResolver? identityResolver
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.telegramFence = telegramFence;
        this.identityResolver = identityResolver;
    }

    internal static InventoryReceiptRepository CreateTelegramFenced(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider,
        TelegramReceiptPreparationFence fence,
        ITelegramIdentityResolver identityResolver
    )
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(fence);
        ArgumentNullException.ThrowIfNull(identityResolver);

        if (!TelegramReceiptMutationPolicy.HasValidMutationConfiguration(fence))
        {
            throw new ArgumentException(
                "Telegram receipt preparation fence is invalid.",
                nameof(fence)
            );
        }

        return new InventoryReceiptRepository(
            unitOfWork,
            dbContext,
            timeProvider,
            fence,
            identityResolver
        );
    }

    public async Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
        Guid ownerId,
        PreparedInventoryReceipt receipt,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(receipt);
        cancellationToken.ThrowIfCancellationRequested();

        var isTelegramFenced = this.telegramFence is not null;
        if (isTelegramFenced)
        {
            if (
                !TelegramReceiptMutationPolicy.MatchesMutationRequest(
                    this.telegramFence,
                    ownerId,
                    receipt.IdempotencyKey
                )
            )
            {
                throw new TelegramReceiptMutationAuthorityException(
                    "Telegram receipt mutation fence validation failed."
                );
            }

            TelegramInboxLockedRow.EnsureCleanScope(
                this.dbContext,
                this.telegramFence!.BindReceipt.Fence.InboxId,
                "record Telegram-fenced inventory receipt"
            );
        }

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        TelegramInboxLockedRow? lockedInboxRow = null;
        VerifiedTelegramBoundInbox? verifiedInbox = null;
        try
        {
            if (isTelegramFenced)
            {
                var fence = this.telegramFence!;
                TelegramInboxLockedRow.EnsureActiveTransaction(
                    this.dbContext,
                    "record Telegram-fenced inventory receipt"
                );
                lockedInboxRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
                    this.dbContext,
                    fence.BotKey,
                    fence.BindReceipt.Fence.InboxId,
                    cancellationToken
                );
                if (lockedInboxRow is null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await transaction.RollbackCleanAsync(cancellationToken);
                    throw new TelegramReceiptMutationAuthorityException(
                        "Telegram receipt authority could not be verified."
                    );
                }

                verifiedInbox = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
                    lockedInboxRow.Row,
                    fence.BotKey,
                    fence.BindReceipt,
                    this.timeProvider,
                    this.identityResolver!,
                    cancellationToken
                );
                if (
                    verifiedInbox is null
                    || !TelegramReceiptMutationPolicy.MatchesRecheckedMutation(
                        fence,
                        verifiedInbox.BoundMessage,
                        ownerId,
                        receipt.IdempotencyKey
                    )
                )
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await transaction.RollbackCleanAsync(cancellationToken);
                    throw new TelegramReceiptMutationAuthorityException(
                        "Telegram receipt authority could not be verified."
                    );
                }
            }

            await InventoryWriteLocks.AcquireIdempotencyLockAsync(
                this.dbContext,
                ownerId,
                receipt.IdempotencyKey,
                cancellationToken
            );

            if (isTelegramFenced)
            {
                await this.EnsureTelegramAuthorityStillValidAsync(
                    lockedInboxRow!,
                    verifiedInbox!,
                    transaction,
                    cancellationToken
                );
            }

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
                    || !string.Equals(
                        existingOperation.Kind,
                        operationKind,
                        StringComparison.Ordinal
                    )
                    || !string.Equals(
                        existingOperation.RequestHash,
                        receipt.RequestHash,
                        StringComparison.Ordinal
                    )
                )
                {
                    if (isTelegramFenced)
                    {
                        await transaction.RollbackCleanAsync(cancellationToken);
                    }

                    return Failure(
                        CommandFailureKind.Conflict,
                        nameof(PreparedInventoryReceipt.IdempotencyKey)
                    );
                }

                if (existingOperation.CommittedAt is null)
                {
                    if (isTelegramFenced)
                    {
                        await transaction.RollbackCleanAsync(cancellationToken);
                    }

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
                    if (isTelegramFenced)
                    {
                        await transaction.RollbackCleanAsync(cancellationToken);
                    }

                    return Failure(
                        CommandFailureKind.InvalidData,
                        nameof(PreparedInventoryReceipt.IdempotencyKey)
                    );
                }

                if (isTelegramFenced)
                {
                    await this.EnsureTelegramAuthorityStillValidAsync(
                        lockedInboxRow!,
                        verifiedInbox!,
                        transaction,
                        cancellationToken
                    );
                }

                var replayed = replayedRows[0];
                await transaction.RollbackCleanAsync(cancellationToken);

                if (isTelegramFenced)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (
                        !TelegramInboxBoundVerification.IsFenceLive(
                            lockedInboxRow!.Row,
                            this.telegramFence!.BindReceipt.Fence,
                            this.timeProvider
                        )
                    )
                    {
                        throw new TelegramReceiptMutationAuthorityException(
                            "Telegram receipt authority expired during replay."
                        );
                    }
                }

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

            await InventoryWriteLocks.AcquireOwnerStockLockAsync(
                this.dbContext,
                ownerId,
                cancellationToken
            );

            if (isTelegramFenced)
            {
                await this.EnsureTelegramAuthorityStillValidAsync(
                    lockedInboxRow!,
                    verifiedInbox!,
                    transaction,
                    cancellationToken
                );
            }

            var resolvedKind = receipt.IngredientKind;
            if (isTelegramFenced)
            {
                string? catalogKind = null;
                string? catalogName = null;
                if (
                    receipt.CanonicalIngredientId is Guid fencedCanonicalId
                    && fencedCanonicalId != Guid.Empty
                )
                {
                    var canonical = await this
                        .unitOfWork.GetTable<CanonicalIngredientRow>()
                        .AsNoTracking()
                        .Where(c => c.Id == fencedCanonicalId && c.IsActive)
                        .Select(c => new { c.Kind, c.Name })
                        .SingleOrDefaultAsync(cancellationToken);
                    if (canonical is not null)
                    {
                        catalogKind = canonical.Kind;
                        catalogName = canonical.Name;
                    }
                }

                if (
                    !TelegramReceiptMutationPolicy.TryValidateCanonicalCatalog(
                        receipt.CanonicalIngredientId,
                        receipt.IngredientKind,
                        receipt.OriginalName,
                        catalogKind,
                        catalogName,
                        out var failureKind,
                        out var failureField,
                        out var fencedResolvedKind
                    )
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return Failure(failureKind, failureField);
                }

                resolvedKind = fencedResolvedKind;

                await this.EnsureTelegramAuthorityStillValidAsync(
                    lockedInboxRow!,
                    verifiedInbox!,
                    transaction,
                    cancellationToken
                );
            }
            else if (receipt.CanonicalIngredientId is Guid canonicalId)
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
                if (isTelegramFenced)
                {
                    var committed = await transaction.TryCommitBeforeAsync(
                        verifiedInbox!.DeadlineUtc,
                        this.timeProvider,
                        cancellationToken
                    );
                    if (!committed)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        throw new TelegramReceiptMutationAuthorityException(
                            "Telegram receipt lease expired before commit."
                        );
                    }
                }
                else
                {
                    await transaction.CommitAsync(cancellationToken);
                }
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
        finally
        {
            lockedInboxRow?.Dispose();
            if (isTelegramFenced)
            {
                ClearChangeTrackerSafely(this.dbContext);
            }
        }
    }

    private async Task EnsureTelegramAuthorityStillValidAsync(
        TelegramInboxLockedRow lockedInboxRow,
        VerifiedTelegramBoundInbox verifiedInbox,
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        var stillValid = await TelegramInboxBoundVerification.TryReverifyIdentityAndFenceAsync(
            lockedInboxRow.Row,
            this.telegramFence!.BindReceipt,
            verifiedInbox.SenderUserId,
            verifiedInbox.VerifiedOwnerUserId,
            verifiedInbox.IdentityId,
            this.timeProvider,
            this.identityResolver!,
            cancellationToken
        );
        if (!stillValid)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await transaction.RollbackCleanAsync(cancellationToken);
            throw new TelegramReceiptMutationAuthorityException(
                "Telegram receipt authority was lost before commit."
            );
        }
    }

    private static void ClearChangeTrackerSafely(BrewBotDbContext dbContext)
    {
        try
        {
            dbContext.ChangeTracker.Clear();
        }
        catch (ObjectDisposedException)
        {
            // Do not mask an in-flight exception if the DbContext was already disposed.
        }
    }

    private static CommandResult<RecordInventoryReceiptResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<RecordInventoryReceiptResult>.Failure(new CommandError(kind, field));
}
