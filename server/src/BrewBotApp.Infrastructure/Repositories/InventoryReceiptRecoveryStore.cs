using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class InventoryReceiptRecoveryStore : IInventoryReceiptRecoveryStore
{
    public const int MaxIdempotencyKeyUtf8Bytes = 256;
    public const string DeliveryFailedCode = "delivery_failed";
    public const string DeliveryExceptionCode = "delivery_exception";
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);

    private readonly IApplicationActorContext actorContext;
    private readonly IServiceScopeFactory scopeFactory;
    private readonly TimeProvider timeProvider;
    private readonly bool isTelegramFenced;
    private readonly bool requirePrimaryTelegramIdentity;
    private readonly TelegramReceiptPreparationFence? telegramFence;

    public InventoryReceiptRecoveryStore(
        IApplicationActorContext actorContext,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider
    )
        : this(
            actorContext,
            scopeFactory,
            timeProvider,
            isTelegramFenced: false,
            requirePrimaryTelegramIdentity: false,
            telegramFence: null
        ) { }

    private InventoryReceiptRecoveryStore(
        IApplicationActorContext actorContext,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        bool isTelegramFenced,
        bool requirePrimaryTelegramIdentity,
        TelegramReceiptPreparationFence? telegramFence
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.isTelegramFenced = isTelegramFenced;
        this.requirePrimaryTelegramIdentity = requirePrimaryTelegramIdentity;
        this.telegramFence = telegramFence;
    }

    internal static InventoryReceiptRecoveryStore CreateTelegramFenced(
        IApplicationActorContext actorContext,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        TelegramReceiptPreparationFence fence
    ) =>
        new(
            actorContext,
            scopeFactory,
            timeProvider,
            isTelegramFenced: true,
            requirePrimaryTelegramIdentity: false,
            telegramFence: fence
        );

    internal static InventoryReceiptRecoveryStore CreateTelegramPrimaryFenced(
        IApplicationActorContext actorContext,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        TelegramReceiptPreparationFence fence
    ) =>
        new(
            actorContext,
            scopeFactory,
            timeProvider,
            isTelegramFenced: true,
            requirePrimaryTelegramIdentity: true,
            telegramFence: fence
        );

    public async Task<ReceiptJournalPrepareResult> PrepareOrGetAsync(
        Guid ownerUserId,
        InventoryReceiptIdentity identity,
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePrepareInputs(identity, arguments, idempotencyKey, out var normalizedKey);
        var serializedArguments = InventoryReceiptJournalSerializer.SerializeArguments(arguments);

        var actorId = this.actorContext.UserId;
        if (
            actorId == Guid.Empty
            || !this.actorContext.CanMutateDomain
            || ownerUserId == Guid.Empty
            || ownerUserId != actorId
        )
        {
            return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.AccessMismatch);
        }

        if (
            this.isTelegramFenced
            && (
                this.telegramFence is null
                || !this.telegramFence.MatchesRequestedIdentity(ownerUserId, actorId, identity)
            )
        )
        {
            return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.AccessMismatch);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "prepare inventory receipt journal entry");

        ITelegramIdentityResolver? identityResolver = null;
        if (this.isTelegramFenced)
        {
            TelegramInboxLockedRow.EnsureCleanScope(
                dbContext,
                this.telegramFence!.BindReceipt.Fence.InboxId,
                "prepare inventory receipt journal entry"
            );
            identityResolver =
                scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>();
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "prepare inventory receipt journal entry");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        TelegramInboxLockedRow? lockedInboxRow = null;
        VerifiedTelegramBoundInbox? verifiedInbox = null;
        try
        {
            if (this.isTelegramFenced)
            {
                var fence = this.telegramFence!;
                lockedInboxRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
                    dbContext,
                    fence.BotKey,
                    fence.BindReceipt.Fence.InboxId,
                    cancellationToken
                );
                if (lockedInboxRow is null)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }

                verifiedInbox = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
                    lockedInboxRow.Row,
                    fence.BotKey,
                    fence.BindReceipt,
                    this.timeProvider,
                    identityResolver!,
                    cancellationToken
                );
                if (
                    verifiedInbox is null
                    || !fence.MatchesRechecked(
                        verifiedInbox.BoundMessage,
                        ownerUserId,
                        actorId,
                        identity
                    )
                    || !this.IsActorStillAuthorized(actorId)
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }
            }

            var lockKeys = ComputePrepareLockKeys(
                identity.Route.BotKey,
                identity.Route.ChatKey,
                identity.UpdateId,
                identity.TelegramMessageId,
                normalizedKey
            );
            foreach (var lockKey in lockKeys)
            {
                await AdvisoryTransactionLock.AcquireAsync(dbContext, lockKey, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Separate fresh read after acquiring deterministic advisory locks in READ COMMITTED.
            var matches = this.requirePrimaryTelegramIdentity
                ? await QueryPrimaryJournalMatchesAsync(
                    dbContext,
                    identity.Route,
                    identity.UpdateId,
                    identity.TelegramMessageId,
                    this.telegramFence!.BindReceipt.Fence.InboxId,
                    normalizedKey,
                    cancellationToken
                )
                : await dbContext
                    .Database.SqlQuery<JournalMatchProjection>(
                        $"""
                        SELECT
                            'update' AS "MatchKind",
                            j.id AS "Id",
                            j.user_id AS "UserId",
                            j.bot_key AS "BotKey",
                            j.chat_key AS "ChatKey",
                            j.thread_key AS "ThreadKey",
                            j.primary_update_id AS "PrimaryUpdateId",
                            j.telegram_message_id AS "TelegramMessageId",
                            j.correlation_id AS "CorrelationId",
                            j.arguments_json::text AS "ArgumentsJson",
                            j.idempotency_key AS "IdempotencyKey",
                            j.execution_state AS "ExecutionState",
                            j.delivery_state AS "DeliveryState",
                            j.lease_until AS "LeaseUntil",
                            j.receipt_result_json::text AS "ReceiptResultJson",
                            j.command_error_json::text AS "CommandErrorJson",
                            j.delivery_failure_code AS "DeliveryFailureCode",
                            j.created_at AS "CreatedAt",
                            j.updated_at AS "UpdatedAt",
                            j.concurrency_version AS "ConcurrencyVersion"
                        FROM brew.inventory_receipt_journal_update u
                        INNER JOIN brew.inventory_receipt_journal j
                            ON j.bot_key = u.bot_key AND j.id = u.journal_id
                        WHERE u.bot_key = {identity.Route.BotKey}
                          AND u.update_id = {identity.UpdateId}
                        UNION ALL
                        SELECT
                            'message' AS "MatchKind",
                            j.id AS "Id",
                            j.user_id AS "UserId",
                            j.bot_key AS "BotKey",
                            j.chat_key AS "ChatKey",
                            j.thread_key AS "ThreadKey",
                            j.primary_update_id AS "PrimaryUpdateId",
                            j.telegram_message_id AS "TelegramMessageId",
                            j.correlation_id AS "CorrelationId",
                            j.arguments_json::text AS "ArgumentsJson",
                            j.idempotency_key AS "IdempotencyKey",
                            j.execution_state AS "ExecutionState",
                            j.delivery_state AS "DeliveryState",
                            j.lease_until AS "LeaseUntil",
                            j.receipt_result_json::text AS "ReceiptResultJson",
                            j.command_error_json::text AS "CommandErrorJson",
                            j.delivery_failure_code AS "DeliveryFailureCode",
                            j.created_at AS "CreatedAt",
                            j.updated_at AS "UpdatedAt",
                            j.concurrency_version AS "ConcurrencyVersion"
                        FROM brew.inventory_receipt_journal j
                        WHERE j.bot_key = {identity.Route.BotKey}
                          AND j.chat_key = {identity.Route.ChatKey}
                          AND j.telegram_message_id = {identity.TelegramMessageId}
                        UNION ALL
                        SELECT
                            'key' AS "MatchKind",
                            j.id AS "Id",
                            j.user_id AS "UserId",
                            j.bot_key AS "BotKey",
                            j.chat_key AS "ChatKey",
                            j.thread_key AS "ThreadKey",
                            j.primary_update_id AS "PrimaryUpdateId",
                            j.telegram_message_id AS "TelegramMessageId",
                            j.correlation_id AS "CorrelationId",
                            j.arguments_json::text AS "ArgumentsJson",
                            j.idempotency_key AS "IdempotencyKey",
                            j.execution_state AS "ExecutionState",
                            j.delivery_state AS "DeliveryState",
                            j.lease_until AS "LeaseUntil",
                            j.receipt_result_json::text AS "ReceiptResultJson",
                            j.command_error_json::text AS "CommandErrorJson",
                            j.delivery_failure_code AS "DeliveryFailureCode",
                            j.created_at AS "CreatedAt",
                            j.updated_at AS "UpdatedAt",
                            j.concurrency_version AS "ConcurrencyVersion"
                        FROM brew.inventory_receipt_journal j
                        WHERE j.idempotency_key = {normalizedKey}
                        """
                    )
                    .ToListAsync(cancellationToken);

            var byUpdateMatches = matches.Where(m => m.MatchKind == "update").ToList();
            var byMessageMatches = matches.Where(m => m.MatchKind == "message").ToList();
            var byCorrelationMatches = matches.Where(m => m.MatchKind == "correlation").ToList();
            if (byUpdateMatches.Count > 1 || byMessageMatches.Count > 1)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict);
            }

            var byUpdate = byUpdateMatches.SingleOrDefault();
            var byMessage = byMessageMatches.SingleOrDefault();
            var byKey = matches.SingleOrDefault(m => m.MatchKind == "key");

            if (byUpdate is not null && byMessage is not null && byUpdate.Id != byMessage.Id)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict);
            }

            if (byUpdate is not null && byMessage is null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict);
            }

            if (byUpdate is not null && byMessage is not null)
            {
                var existingProjection = byUpdate.ToProjection();
                if (
                    existingProjection.UserId != actorId
                    || ToRoute(existingProjection) != identity.Route
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }

                if (this.requirePrimaryTelegramIdentity)
                {
                    if (
                        (byKey is not null && byKey.Id != existingProjection.Id)
                        || byCorrelationMatches.Any(m => m.Id != existingProjection.Id)
                        || !TelegramReceiptMutationPolicy.MatchesPrimaryJournalEntry(
                            this.telegramFence,
                            ownerUserId,
                            actorId,
                            existingProjection.UserId,
                            existingProjection.BotKey,
                            existingProjection.ChatKey,
                            existingProjection.ThreadKey,
                            existingProjection.PrimaryUpdateId,
                            existingProjection.TelegramMessageId,
                            existingProjection.CorrelationId
                        )
                    )
                    {
                        await transaction.RollbackCleanAsync(cancellationToken);
                        return new ReceiptJournalPrepareResult(
                            ReceiptJournalPrepareStatus.Conflict
                        );
                    }
                }

                if (
                    this.isTelegramFenced
                    && !await this.ReverifyTelegramFenceAfterWaitAsync(
                        lockedInboxRow!,
                        verifiedInbox!,
                        actorId,
                        identityResolver!,
                        cancellationToken
                    )
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                if (
                    this.isTelegramFenced
                    && (
                        !TelegramInboxBoundVerification.IsFenceLive(
                            lockedInboxRow!.Row,
                            this.telegramFence!.BindReceipt.Fence,
                            this.timeProvider
                        ) || !this.IsActorStillAuthorized(actorId)
                    )
                )
                {
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }

                cancellationToken.ThrowIfCancellationRequested();
                return new ReceiptJournalPrepareResult(
                    ReceiptJournalPrepareStatus.Existing,
                    ToRecord(existingProjection)
                );
            }

            if (byUpdate is null && byMessage is not null)
            {
                if (
                    byMessage.UserId != actorId
                    || ToRoute(byMessage.ToProjection()) != identity.Route
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }

                if (this.requirePrimaryTelegramIdentity)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict);
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (
                    this.isTelegramFenced
                    && (
                        !TelegramInboxBoundVerification.IsFenceLive(
                            lockedInboxRow!.Row,
                            this.telegramFence!.BindReceipt.Fence,
                            this.timeProvider
                        ) || !this.IsActorStillAuthorized(actorId)
                    )
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }

                var aliasNowUtc = this.GetUtcTimestampOrThrow();
                var aliasInserted = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO brew.inventory_receipt_journal_update (
                        bot_key,
                        update_id,
                        journal_id,
                        created_at
                    )
                    VALUES (
                        {identity.Route.BotKey},
                        {identity.UpdateId},
                        {byMessage.Id},
                        {aliasNowUtc}
                    )
                    """,
                    cancellationToken
                );
                if (aliasInserted != 1)
                {
                    throw new InvalidOperationException(
                        "Unexpected affected row count when binding inventory receipt update alias."
                    );
                }

                if (this.isTelegramFenced)
                {
                    if (
                        !await this.ReverifyTelegramFenceAfterWaitAsync(
                            lockedInboxRow!,
                            verifiedInbox!,
                            actorId,
                            identityResolver!,
                            cancellationToken
                        )
                    )
                    {
                        await transaction.RollbackCleanAsync(cancellationToken);
                        return new ReceiptJournalPrepareResult(
                            ReceiptJournalPrepareStatus.AccessMismatch
                        );
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (
                        !await transaction.TryCommitBeforeAsync(
                            verifiedInbox!.DeadlineUtc,
                            this.timeProvider,
                            cancellationToken
                        )
                    )
                    {
                        return new ReceiptJournalPrepareResult(
                            ReceiptJournalPrepareStatus.AccessMismatch
                        );
                    }
                }
                else
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return new ReceiptJournalPrepareResult(
                    ReceiptJournalPrepareStatus.Existing,
                    ToRecord(byMessage.ToProjection())
                );
            }

            if (byKey is not null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict);
            }

            if (this.requirePrimaryTelegramIdentity && byCorrelationMatches.Count > 0)
            {
                var status = byCorrelationMatches.Any(m =>
                    m.UserId != actorId || ToRoute(m.ToProjection()) != identity.Route
                )
                    ? ReceiptJournalPrepareStatus.AccessMismatch
                    : ReceiptJournalPrepareStatus.Conflict;
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalPrepareResult(status);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (
                this.isTelegramFenced
                && (
                    !TelegramInboxBoundVerification.IsFenceLive(
                        lockedInboxRow!.Row,
                        this.telegramFence!.BindReceipt.Fence,
                        this.timeProvider
                    ) || !this.IsActorStillAuthorized(actorId)
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.AccessMismatch);
            }

            var nowUtc = this.GetUtcTimestampOrThrow();
            var entryId = Guid.NewGuid();
            const string preparedState = "Prepared";
            const string notReadyState = "NotReady";

            var journalInserted = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO brew.inventory_receipt_journal (
                    id,
                    user_id,
                    bot_key,
                    chat_key,
                    thread_key,
                    primary_update_id,
                    telegram_message_id,
                    correlation_id,
                    arguments_json,
                    idempotency_key,
                    execution_state,
                    delivery_state,
                    lease_until,
                    receipt_result_json,
                    command_error_json,
                    delivery_failure_code,
                    created_at,
                    updated_at,
                    concurrency_version
                )
                VALUES (
                    {entryId},
                    {actorId},
                    {identity.Route.BotKey},
                    {identity.Route.ChatKey},
                    {identity.Route.ThreadKey},
                    {identity.UpdateId},
                    {identity.TelegramMessageId},
                    {identity.CorrelationId},
                    CAST({serializedArguments} AS jsonb),
                    {normalizedKey},
                    {preparedState},
                    {notReadyState},
                    NULL,
                    NULL,
                    NULL,
                    NULL,
                    {nowUtc},
                    {nowUtc},
                    {1L}
                )
                """,
                cancellationToken
            );
            if (journalInserted != 1)
            {
                throw new InvalidOperationException(
                    "Unexpected affected row count when creating inventory receipt journal entry."
                );
            }

            var primaryAliasInserted = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO brew.inventory_receipt_journal_update (
                    bot_key,
                    update_id,
                    journal_id,
                    created_at
                )
                VALUES (
                    {identity.Route.BotKey},
                    {identity.UpdateId},
                    {entryId},
                    {nowUtc}
                )
                """,
                cancellationToken
            );
            if (primaryAliasInserted != 1)
            {
                throw new InvalidOperationException(
                    "Unexpected affected row count when creating primary inventory receipt update alias."
                );
            }

            if (this.isTelegramFenced)
            {
                if (
                    !await this.ReverifyTelegramFenceAfterWaitAsync(
                        lockedInboxRow!,
                        verifiedInbox!,
                        actorId,
                        identityResolver!,
                        cancellationToken
                    )
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (
                    !await transaction.TryCommitBeforeAsync(
                        verifiedInbox!.DeadlineUtc,
                        this.timeProvider,
                        cancellationToken
                    )
                )
                {
                    return new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.AccessMismatch
                    );
                }
            }
            else
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new ReceiptJournalPrepareResult(
                ReceiptJournalPrepareStatus.Created,
                new PreparedInventoryReceiptRecord(
                    EntryId: entryId,
                    OwnerUserId: actorId,
                    TrustedRoute: identity.Route,
                    PrimaryUpdateId: identity.UpdateId,
                    TelegramMessageId: identity.TelegramMessageId,
                    CorrelationId: identity.CorrelationId,
                    Arguments: arguments,
                    IdempotencyKey: normalizedKey,
                    ExecutionState: InventoryReceiptExecutionState.Prepared,
                    DeliveryState: InventoryReceiptDeliveryState.NotReady,
                    Version: 1L
                )
            );
        }
        finally
        {
            lockedInboxRow?.Dispose();
        }
    }

    public async Task<ReceiptJournalLookupResult> TryGetByIdentityAsync(
        Guid ownerUserId,
        InventoryReceiptRecoveryLookup lookup,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateLookupInputs(lookup);

        var actorId = this.actorContext.UserId;
        if (
            actorId == Guid.Empty
            || !this.actorContext.CanMutateDomain
            || ownerUserId == Guid.Empty
            || ownerUserId != actorId
        )
        {
            return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch);
        }

        if (this.requirePrimaryTelegramIdentity)
        {
            return await this.TryGetByPrimaryTelegramIdentityAsync(
                ownerUserId,
                actorId,
                lookup,
                cancellationToken
            );
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        EnsureCleanScope(dbContext, "lookup inventory receipt journal entry");

        // Single SQL statement guarantees one coherent MVCC snapshot across both indexes with no writes.
        var matches = await dbContext
            .Database.SqlQuery<JournalMatchProjection>(
                $"""
                SELECT
                    'update' AS "MatchKind",
                    j.id AS "Id",
                    j.user_id AS "UserId",
                    j.bot_key AS "BotKey",
                    j.chat_key AS "ChatKey",
                    j.thread_key AS "ThreadKey",
                    j.primary_update_id AS "PrimaryUpdateId",
                    j.telegram_message_id AS "TelegramMessageId",
                    j.correlation_id AS "CorrelationId",
                    j.arguments_json::text AS "ArgumentsJson",
                    j.idempotency_key AS "IdempotencyKey",
                    j.execution_state AS "ExecutionState",
                    j.delivery_state AS "DeliveryState",
                    j.lease_until AS "LeaseUntil",
                    j.receipt_result_json::text AS "ReceiptResultJson",
                    j.command_error_json::text AS "CommandErrorJson",
                    j.delivery_failure_code AS "DeliveryFailureCode",
                    j.created_at AS "CreatedAt",
                    j.updated_at AS "UpdatedAt",
                    j.concurrency_version AS "ConcurrencyVersion"
                FROM brew.inventory_receipt_journal_update u
                INNER JOIN brew.inventory_receipt_journal j
                    ON j.bot_key = u.bot_key AND j.id = u.journal_id
                WHERE u.bot_key = {lookup.Route.BotKey}
                  AND u.update_id = {lookup.UpdateId}
                UNION ALL
                SELECT
                    'message' AS "MatchKind",
                    j.id AS "Id",
                    j.user_id AS "UserId",
                    j.bot_key AS "BotKey",
                    j.chat_key AS "ChatKey",
                    j.thread_key AS "ThreadKey",
                    j.primary_update_id AS "PrimaryUpdateId",
                    j.telegram_message_id AS "TelegramMessageId",
                    j.correlation_id AS "CorrelationId",
                    j.arguments_json::text AS "ArgumentsJson",
                    j.idempotency_key AS "IdempotencyKey",
                    j.execution_state AS "ExecutionState",
                    j.delivery_state AS "DeliveryState",
                    j.lease_until AS "LeaseUntil",
                    j.receipt_result_json::text AS "ReceiptResultJson",
                    j.command_error_json::text AS "CommandErrorJson",
                    j.delivery_failure_code AS "DeliveryFailureCode",
                    j.created_at AS "CreatedAt",
                    j.updated_at AS "UpdatedAt",
                    j.concurrency_version AS "ConcurrencyVersion"
                FROM brew.inventory_receipt_journal j
                WHERE j.bot_key = {lookup.Route.BotKey}
                  AND j.chat_key = {lookup.Route.ChatKey}
                  AND j.telegram_message_id = {lookup.TelegramMessageId}
                """
            )
            .ToListAsync(cancellationToken);

        var byUpdate = matches.SingleOrDefault(m => m.MatchKind == "update");
        var byMessage = matches.SingleOrDefault(m => m.MatchKind == "message");

        if (byUpdate is not null && byMessage is not null && byUpdate.Id != byMessage.Id)
        {
            return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict);
        }

        if (byUpdate is not null && byMessage is null)
        {
            if (byUpdate.UserId != actorId || ToRoute(byUpdate.ToProjection()) != lookup.Route)
            {
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch);
            }

            return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict);
        }

        var target = byMessage ?? byUpdate;
        if (target is null)
        {
            return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.NotFound);
        }

        var targetProjection = target.ToProjection();
        if (targetProjection.UserId != actorId || ToRoute(targetProjection) != lookup.Route)
        {
            return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch);
        }

        return new ReceiptJournalLookupResult(
            ReceiptJournalLookupStatus.Found,
            ToRecord(targetProjection)
        );
    }

    private async Task<ReceiptJournalLookupResult> TryGetByPrimaryTelegramIdentityAsync(
        Guid ownerUserId,
        Guid actorId,
        InventoryReceiptRecoveryLookup lookup,
        CancellationToken cancellationToken
    )
    {
        if (
            this.telegramFence is null
            || !this.telegramFence.MatchesRequestedLookup(ownerUserId, actorId, lookup)
        )
        {
            return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch);
        }

        var fence = this.telegramFence;
        var inboxId = fence.BindReceipt.Fence.InboxId;
        var deterministicKey = TelegramReceiptMutationPolicy.FormatIdempotencyKey(inboxId);

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "lookup inventory receipt journal entry");
        TelegramInboxLockedRow.EnsureCleanScope(
            dbContext,
            inboxId,
            "lookup inventory receipt journal entry"
        );
        var identityResolver =
            scope.ServiceProvider.GetRequiredService<ITelegramIdentityResolver>();

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "lookup inventory receipt journal entry");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        TelegramInboxLockedRow? lockedInboxRow = null;
        try
        {
            lockedInboxRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
                dbContext,
                fence.BotKey,
                inboxId,
                cancellationToken
            );
            if (lockedInboxRow is null)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch);
            }

            var verifiedInbox = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
                lockedInboxRow.Row,
                fence.BotKey,
                fence.BindReceipt,
                this.timeProvider,
                identityResolver,
                cancellationToken
            );
            if (
                verifiedInbox is null
                || !fence.MatchesRechecked(
                    verifiedInbox.BoundMessage,
                    ownerUserId,
                    actorId,
                    fence.ToExpectedIdentity()
                )
                || !this.IsActorStillAuthorized(actorId)
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch);
            }

            var matches = await QueryPrimaryJournalMatchesAsync(
                dbContext,
                lookup.Route,
                lookup.UpdateId,
                lookup.TelegramMessageId,
                inboxId,
                deterministicKey,
                cancellationToken
            );

            var byUpdate = matches.Where(m => m.MatchKind == "update").ToList();
            var byMessage = matches.Where(m => m.MatchKind == "message").ToList();
            var otherCollisions = matches
                .Where(m => m.MatchKind is "correlation" or "key")
                .ToList();

            if (byUpdate.Count > 1 || byMessage.Count > 1)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict);
            }

            if (byUpdate.Count == 1 && byMessage.Count == 1 && byUpdate[0].Id != byMessage[0].Id)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict);
            }

            if (byUpdate.Count == 1 && byMessage.Count == 0)
            {
                var status =
                    byUpdate[0].UserId != actorId
                    || ToRoute(byUpdate[0].ToProjection()) != lookup.Route
                        ? ReceiptJournalLookupStatus.AccessMismatch
                        : ReceiptJournalLookupStatus.Conflict;
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(status);
            }

            if (byUpdate.Count == 0 && byMessage.Count == 1)
            {
                var status =
                    byMessage[0].UserId != actorId
                    || ToRoute(byMessage[0].ToProjection()) != lookup.Route
                        ? ReceiptJournalLookupStatus.AccessMismatch
                        : ReceiptJournalLookupStatus.Conflict;
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(status);
            }

            if (byUpdate.Count == 0 && byMessage.Count == 0)
            {
                if (otherCollisions.Count > 0)
                {
                    var status = otherCollisions.Any(m =>
                        m.UserId != actorId || ToRoute(m.ToProjection()) != lookup.Route
                    )
                        ? ReceiptJournalLookupStatus.AccessMismatch
                        : ReceiptJournalLookupStatus.Conflict;
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return new ReceiptJournalLookupResult(status);
                }

                await transaction.RollbackCleanAsync(cancellationToken);
                if (
                    !TelegramInboxBoundVerification.IsFenceLive(
                        lockedInboxRow.Row,
                        fence.BindReceipt.Fence,
                        this.timeProvider
                    ) || !this.IsActorStillAuthorized(actorId)
                )
                {
                    return new ReceiptJournalLookupResult(
                        ReceiptJournalLookupStatus.AccessMismatch
                    );
                }

                cancellationToken.ThrowIfCancellationRequested();
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.NotFound);
            }

            var targetProjection = byUpdate[0].ToProjection();
            if (otherCollisions.Any(m => m.Id != targetProjection.Id))
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict);
            }

            if (
                !TelegramReceiptMutationPolicy.MatchesPrimaryJournalEntry(
                    fence,
                    ownerUserId,
                    actorId,
                    targetProjection.UserId,
                    targetProjection.BotKey,
                    targetProjection.ChatKey,
                    targetProjection.ThreadKey,
                    targetProjection.PrimaryUpdateId,
                    targetProjection.TelegramMessageId,
                    targetProjection.CorrelationId
                )
            )
            {
                var status =
                    targetProjection.UserId != actorId || ToRoute(targetProjection) != lookup.Route
                        ? ReceiptJournalLookupStatus.AccessMismatch
                        : ReceiptJournalLookupStatus.Conflict;
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptJournalLookupResult(status);
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            if (
                !TelegramInboxBoundVerification.IsFenceLive(
                    lockedInboxRow.Row,
                    fence.BindReceipt.Fence,
                    this.timeProvider
                ) || !this.IsActorStillAuthorized(actorId)
            )
            {
                return new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new ReceiptJournalLookupResult(
                ReceiptJournalLookupStatus.Found,
                ToRecord(targetProjection)
            );
        }
        finally
        {
            lockedInboxRow?.Dispose();
        }
    }

    private static Task<List<JournalMatchProjection>> QueryPrimaryJournalMatchesAsync(
        BrewBotDbContext dbContext,
        InventoryReceiptRoute route,
        long updateId,
        long telegramMessageId,
        Guid inboxId,
        string idempotencyKey,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Database.SqlQuery<JournalMatchProjection>(
                $"""
                SELECT
                    'update' AS "MatchKind",
                    j.id AS "Id",
                    j.user_id AS "UserId",
                    j.bot_key AS "BotKey",
                    j.chat_key AS "ChatKey",
                    j.thread_key AS "ThreadKey",
                    j.primary_update_id AS "PrimaryUpdateId",
                    j.telegram_message_id AS "TelegramMessageId",
                    j.correlation_id AS "CorrelationId",
                    j.arguments_json::text AS "ArgumentsJson",
                    j.idempotency_key AS "IdempotencyKey",
                    j.execution_state AS "ExecutionState",
                    j.delivery_state AS "DeliveryState",
                    j.lease_until AS "LeaseUntil",
                    j.receipt_result_json::text AS "ReceiptResultJson",
                    j.command_error_json::text AS "CommandErrorJson",
                    j.delivery_failure_code AS "DeliveryFailureCode",
                    j.created_at AS "CreatedAt",
                    j.updated_at AS "UpdatedAt",
                    j.concurrency_version AS "ConcurrencyVersion"
                FROM brew.inventory_receipt_journal_update u
                INNER JOIN brew.inventory_receipt_journal j
                    ON j.bot_key = u.bot_key AND j.id = u.journal_id
                WHERE u.bot_key = {route.BotKey}
                  AND u.update_id = {updateId}
                UNION ALL
                SELECT
                    'message' AS "MatchKind",
                    j.id AS "Id",
                    j.user_id AS "UserId",
                    j.bot_key AS "BotKey",
                    j.chat_key AS "ChatKey",
                    j.thread_key AS "ThreadKey",
                    j.primary_update_id AS "PrimaryUpdateId",
                    j.telegram_message_id AS "TelegramMessageId",
                    j.correlation_id AS "CorrelationId",
                    j.arguments_json::text AS "ArgumentsJson",
                    j.idempotency_key AS "IdempotencyKey",
                    j.execution_state AS "ExecutionState",
                    j.delivery_state AS "DeliveryState",
                    j.lease_until AS "LeaseUntil",
                    j.receipt_result_json::text AS "ReceiptResultJson",
                    j.command_error_json::text AS "CommandErrorJson",
                    j.delivery_failure_code AS "DeliveryFailureCode",
                    j.created_at AS "CreatedAt",
                    j.updated_at AS "UpdatedAt",
                    j.concurrency_version AS "ConcurrencyVersion"
                FROM brew.inventory_receipt_journal j
                WHERE j.bot_key = {route.BotKey}
                  AND j.chat_key = {route.ChatKey}
                  AND j.telegram_message_id = {telegramMessageId}
                UNION ALL
                SELECT
                    'correlation' AS "MatchKind",
                    j.id AS "Id",
                    j.user_id AS "UserId",
                    j.bot_key AS "BotKey",
                    j.chat_key AS "ChatKey",
                    j.thread_key AS "ThreadKey",
                    j.primary_update_id AS "PrimaryUpdateId",
                    j.telegram_message_id AS "TelegramMessageId",
                    j.correlation_id AS "CorrelationId",
                    j.arguments_json::text AS "ArgumentsJson",
                    j.idempotency_key AS "IdempotencyKey",
                    j.execution_state AS "ExecutionState",
                    j.delivery_state AS "DeliveryState",
                    j.lease_until AS "LeaseUntil",
                    j.receipt_result_json::text AS "ReceiptResultJson",
                    j.command_error_json::text AS "CommandErrorJson",
                    j.delivery_failure_code AS "DeliveryFailureCode",
                    j.created_at AS "CreatedAt",
                    j.updated_at AS "UpdatedAt",
                    j.concurrency_version AS "ConcurrencyVersion"
                FROM brew.inventory_receipt_journal j
                WHERE j.correlation_id = {inboxId}
                UNION ALL
                SELECT
                    'key' AS "MatchKind",
                    j.id AS "Id",
                    j.user_id AS "UserId",
                    j.bot_key AS "BotKey",
                    j.chat_key AS "ChatKey",
                    j.thread_key AS "ThreadKey",
                    j.primary_update_id AS "PrimaryUpdateId",
                    j.telegram_message_id AS "TelegramMessageId",
                    j.correlation_id AS "CorrelationId",
                    j.arguments_json::text AS "ArgumentsJson",
                    j.idempotency_key AS "IdempotencyKey",
                    j.execution_state AS "ExecutionState",
                    j.delivery_state AS "DeliveryState",
                    j.lease_until AS "LeaseUntil",
                    j.receipt_result_json::text AS "ReceiptResultJson",
                    j.command_error_json::text AS "CommandErrorJson",
                    j.delivery_failure_code AS "DeliveryFailureCode",
                    j.created_at AS "CreatedAt",
                    j.updated_at AS "UpdatedAt",
                    j.concurrency_version AS "ConcurrencyVersion"
                FROM brew.inventory_receipt_journal j
                WHERE j.idempotency_key = {idempotencyKey}
                """
            )
            .ToListAsync(cancellationToken);

    public async Task<ReceiptClaimResult> TryClaimExecutionAsync(
        Guid entryId,
        ReceiptExecutionClaimMode mode = ReceiptExecutionClaimMode.InitialOnly,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(mode),
                "Execution claim mode must be a defined ReceiptExecutionClaimMode value."
            );
        }

        if (!TryGetAuthorizedActorId(out var actorId) || entryId == Guid.Empty)
        {
            return new ReceiptClaimResult(ReceiptClaimStatus.NotFound);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "claim inventory receipt execution");

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "claim inventory receipt execution");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        var row = await LockOwnedRowForUpdateAsync(dbContext, entryId, actorId, cancellationToken);
        if (row is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.NotFound);
        }

        // Sample clock strictly after acquiring row lock.
        var nowUtc = this.GetUtcTimestampOrThrow();
        var executionState = ParseExecutionState(row.ExecutionState);

        if (
            executionState
            is InventoryReceiptExecutionState.Succeeded
                or InventoryReceiptExecutionState.Failed
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.NotEligible, Entry: ToRecord(row));
        }

        if (executionState == InventoryReceiptExecutionState.CommitOutcomeUnknown)
        {
            if (mode != ReceiptExecutionClaimMode.AllowRecovery)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptClaimResult(
                    ReceiptClaimStatus.RecoveryRequired,
                    Entry: ToRecord(row)
                );
            }
        }
        else if (executionState == InventoryReceiptExecutionState.Executing)
        {
            if (IsLeaseActive(row.LeaseUntil, nowUtc))
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptClaimResult(ReceiptClaimStatus.Busy, Entry: ToRecord(row));
            }

            if (mode != ReceiptExecutionClaimMode.AllowRecovery)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return new ReceiptClaimResult(
                    ReceiptClaimStatus.RecoveryRequired,
                    Entry: ToRecord(row)
                );
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!TryComputeClaimLease(nowUtc, row.UpdatedAt, out var leaseUntil))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.Busy);
        }

        var nextUpdatedAt = nowUtc;
        var nextVersion = checked(row.ConcurrencyVersion + 1);
        const string executingState = "Executing";
        const string notReadyState = "NotReady";

        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE brew.inventory_receipt_journal
            SET execution_state = {executingState},
                delivery_state = {notReadyState},
                lease_until = {leaseUntil},
                receipt_result_json = NULL,
                command_error_json = NULL,
                delivery_failure_code = NULL,
                updated_at = {nextUpdatedAt},
                concurrency_version = {nextVersion}
            WHERE id = {entryId}
              AND user_id = {actorId}
              AND concurrency_version = {row.ConcurrencyVersion}
            """,
            cancellationToken
        );
        EnsureSingleRowUpdated(affected, "claim inventory receipt execution");

        if (
            !await transaction.TryCommitBeforeAsync(
                leaseUntil,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return new ReceiptClaimResult(ReceiptClaimStatus.Busy);
        }
        var updated = row with
        {
            ExecutionState = executingState,
            DeliveryState = notReadyState,
            LeaseUntil = leaseUntil,
            ReceiptResultJson = null,
            CommandErrorJson = null,
            DeliveryFailureCode = null,
            UpdatedAt = nextUpdatedAt,
            ConcurrencyVersion = nextVersion,
        };
        return new ReceiptClaimResult(ReceiptClaimStatus.Claimed, nextVersion, ToRecord(updated));
    }

    public async Task<ReceiptMutationResult> SaveExecutionSuccessAsync(
        Guid entryId,
        long fencingToken,
        RecordInventoryReceiptResult receipt,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var serializedReceipt = InventoryReceiptJournalSerializer.SerializeReceiptResult(receipt);

        if (!TryGetAuthorizedActorId(out var actorId) || entryId == Guid.Empty)
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "save inventory receipt execution success");

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "save inventory receipt execution success");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        var row = await LockOwnedRowForUpdateAsync(dbContext, entryId, actorId, cancellationToken);
        if (row is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        var nowUtc = this.GetUtcTimestampOrThrow();
        if (!CanSaveExecutionOutcome(row, fencingToken, nowUtc))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(
                ReceiptMutationStatus.StaleFencingToken,
                ToRecord(row)
            );
        }

        cancellationToken.ThrowIfCancellationRequested();
        var nextUpdatedAt = ClampUpdatedAt(nowUtc, row.UpdatedAt);
        var nextVersion = checked(row.ConcurrencyVersion + 1);
        const string succeededState = "Succeeded";
        const string pendingState = "Pending";

        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE brew.inventory_receipt_journal
            SET execution_state = {succeededState},
                delivery_state = {pendingState},
                lease_until = NULL,
                receipt_result_json = CAST({serializedReceipt} AS jsonb),
                command_error_json = NULL,
                delivery_failure_code = NULL,
                updated_at = {nextUpdatedAt},
                concurrency_version = {nextVersion}
            WHERE id = {entryId}
              AND user_id = {actorId}
              AND concurrency_version = {row.ConcurrencyVersion}
            """,
            cancellationToken
        );
        EnsureSingleRowUpdated(affected, "save inventory receipt execution success");

        if (
            !await transaction.TryCommitBeforeAsync(
                row.LeaseUntil!.Value,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken);
        }
        var updated = row with
        {
            ExecutionState = succeededState,
            DeliveryState = pendingState,
            LeaseUntil = null,
            ReceiptResultJson = serializedReceipt,
            CommandErrorJson = null,
            DeliveryFailureCode = null,
            UpdatedAt = nextUpdatedAt,
            ConcurrencyVersion = nextVersion,
        };
        return new ReceiptMutationResult(ReceiptMutationStatus.Updated, ToRecord(updated));
    }

    public async Task<ReceiptMutationResult> SaveExecutionFailureAsync(
        Guid entryId,
        long fencingToken,
        CommandError error,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var serializedError = InventoryReceiptJournalSerializer.SerializeCommandError(error);

        if (!TryGetAuthorizedActorId(out var actorId) || entryId == Guid.Empty)
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "save inventory receipt execution failure");

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "save inventory receipt execution failure");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        var row = await LockOwnedRowForUpdateAsync(dbContext, entryId, actorId, cancellationToken);
        if (row is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        var nowUtc = this.GetUtcTimestampOrThrow();
        if (!CanSaveExecutionOutcome(row, fencingToken, nowUtc))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(
                ReceiptMutationStatus.StaleFencingToken,
                ToRecord(row)
            );
        }

        cancellationToken.ThrowIfCancellationRequested();
        var nextUpdatedAt = ClampUpdatedAt(nowUtc, row.UpdatedAt);
        var nextVersion = checked(row.ConcurrencyVersion + 1);
        const string failedState = "Failed";
        const string notReadyState = "NotReady";

        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE brew.inventory_receipt_journal
            SET execution_state = {failedState},
                delivery_state = {notReadyState},
                lease_until = NULL,
                receipt_result_json = NULL,
                command_error_json = CAST({serializedError} AS jsonb),
                delivery_failure_code = NULL,
                updated_at = {nextUpdatedAt},
                concurrency_version = {nextVersion}
            WHERE id = {entryId}
              AND user_id = {actorId}
              AND concurrency_version = {row.ConcurrencyVersion}
            """,
            cancellationToken
        );
        EnsureSingleRowUpdated(affected, "save inventory receipt execution failure");

        if (
            !await transaction.TryCommitBeforeAsync(
                row.LeaseUntil!.Value,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken);
        }
        var updated = row with
        {
            ExecutionState = failedState,
            DeliveryState = notReadyState,
            LeaseUntil = null,
            ReceiptResultJson = null,
            CommandErrorJson = serializedError,
            DeliveryFailureCode = null,
            UpdatedAt = nextUpdatedAt,
            ConcurrencyVersion = nextVersion,
        };
        return new ReceiptMutationResult(ReceiptMutationStatus.Updated, ToRecord(updated));
    }

    public async Task<ReceiptMutationResult> SaveCommitOutcomeUnknownAsync(
        Guid entryId,
        long fencingToken,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetAuthorizedActorId(out var actorId) || entryId == Guid.Empty)
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "save inventory receipt unknown outcome");

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "save inventory receipt unknown outcome");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        var row = await LockOwnedRowForUpdateAsync(dbContext, entryId, actorId, cancellationToken);
        if (row is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        var nowUtc = this.GetUtcTimestampOrThrow();
        if (!CanSaveExecutionOutcome(row, fencingToken, nowUtc))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(
                ReceiptMutationStatus.StaleFencingToken,
                ToRecord(row)
            );
        }

        cancellationToken.ThrowIfCancellationRequested();
        var nextUpdatedAt = ClampUpdatedAt(nowUtc, row.UpdatedAt);
        var nextVersion = checked(row.ConcurrencyVersion + 1);
        const string unknownState = "CommitOutcomeUnknown";
        const string notReadyState = "NotReady";

        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE brew.inventory_receipt_journal
            SET execution_state = {unknownState},
                delivery_state = {notReadyState},
                lease_until = NULL,
                receipt_result_json = NULL,
                command_error_json = NULL,
                delivery_failure_code = NULL,
                updated_at = {nextUpdatedAt},
                concurrency_version = {nextVersion}
            WHERE id = {entryId}
              AND user_id = {actorId}
              AND concurrency_version = {row.ConcurrencyVersion}
            """,
            cancellationToken
        );
        EnsureSingleRowUpdated(affected, "save inventory receipt unknown outcome");

        if (
            !await transaction.TryCommitBeforeAsync(
                row.LeaseUntil!.Value,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken);
        }
        var updated = row with
        {
            ExecutionState = unknownState,
            DeliveryState = notReadyState,
            LeaseUntil = null,
            ReceiptResultJson = null,
            CommandErrorJson = null,
            DeliveryFailureCode = null,
            UpdatedAt = nextUpdatedAt,
            ConcurrencyVersion = nextVersion,
        };
        return new ReceiptMutationResult(ReceiptMutationStatus.Updated, ToRecord(updated));
    }

    public async Task<ReceiptClaimResult> TryClaimDeliveryAsync(
        Guid entryId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetAuthorizedActorId(out var actorId) || entryId == Guid.Empty)
        {
            return new ReceiptClaimResult(ReceiptClaimStatus.NotFound);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "claim inventory receipt delivery");

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "claim inventory receipt delivery");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        var row = await LockOwnedRowForUpdateAsync(dbContext, entryId, actorId, cancellationToken);
        if (row is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.NotFound);
        }

        var nowUtc = this.GetUtcTimestampOrThrow();
        var executionState = ParseExecutionState(row.ExecutionState);
        var deliveryState = ParseDeliveryState(row.DeliveryState);

        if (
            executionState != InventoryReceiptExecutionState.Succeeded
            || row.ReceiptResultJson is null
            || deliveryState == InventoryReceiptDeliveryState.Delivered
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.NotEligible, Entry: ToRecord(row));
        }

        if (
            deliveryState == InventoryReceiptDeliveryState.Delivering
            && IsLeaseActive(row.LeaseUntil, nowUtc)
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.Busy, Entry: ToRecord(row));
        }

        // Ordinary MVCC snapshot read (no FOR UPDATE) after acquiring the journal row lock avoids lock inversion.
        var linkedOutboxIds = await dbContext
            .Database.SqlQuery<Guid>(
                $"""
                SELECT o.id AS "Value"
                FROM brew.telegram_reply_outbox AS o
                WHERE o.receipt_journal_id = {entryId}
                LIMIT 1
                """
            )
            .ToListAsync(cancellationToken);
        if (linkedOutboxIds.Count != 0)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.Busy, Entry: ToRecord(row));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!TryComputeClaimLease(nowUtc, row.UpdatedAt, out var leaseUntil))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptClaimResult(ReceiptClaimStatus.Busy);
        }

        var nextUpdatedAt = nowUtc;
        var nextVersion = checked(row.ConcurrencyVersion + 1);
        const string deliveringState = "Delivering";

        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE brew.inventory_receipt_journal
            SET delivery_state = {deliveringState},
                lease_until = {leaseUntil},
                delivery_failure_code = NULL,
                updated_at = {nextUpdatedAt},
                concurrency_version = {nextVersion}
            WHERE id = {entryId}
              AND user_id = {actorId}
              AND concurrency_version = {row.ConcurrencyVersion}
            """,
            cancellationToken
        );
        EnsureSingleRowUpdated(affected, "claim inventory receipt delivery");

        if (
            !await transaction.TryCommitBeforeAsync(
                leaseUntil,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return new ReceiptClaimResult(ReceiptClaimStatus.Busy);
        }
        var updated = row with
        {
            DeliveryState = deliveringState,
            LeaseUntil = leaseUntil,
            DeliveryFailureCode = null,
            UpdatedAt = nextUpdatedAt,
            ConcurrencyVersion = nextVersion,
        };
        return new ReceiptClaimResult(ReceiptClaimStatus.Claimed, nextVersion, ToRecord(updated));
    }

    public async Task<ReceiptMutationResult> SaveDeliverySucceededAsync(
        Guid entryId,
        long fencingToken,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetAuthorizedActorId(out var actorId) || entryId == Guid.Empty)
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "save inventory receipt delivery success");

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "save inventory receipt delivery success");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        var row = await LockOwnedRowForUpdateAsync(dbContext, entryId, actorId, cancellationToken);
        if (row is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        var nowUtc = this.GetUtcTimestampOrThrow();
        if (!CanSaveDeliveryOutcome(row, fencingToken, nowUtc))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(
                ReceiptMutationStatus.StaleFencingToken,
                ToRecord(row)
            );
        }

        cancellationToken.ThrowIfCancellationRequested();
        var nextUpdatedAt = ClampUpdatedAt(nowUtc, row.UpdatedAt);
        var nextVersion = checked(row.ConcurrencyVersion + 1);
        const string deliveredState = "Delivered";

        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE brew.inventory_receipt_journal
            SET delivery_state = {deliveredState},
                lease_until = NULL,
                delivery_failure_code = NULL,
                updated_at = {nextUpdatedAt},
                concurrency_version = {nextVersion}
            WHERE id = {entryId}
              AND user_id = {actorId}
              AND concurrency_version = {row.ConcurrencyVersion}
            """,
            cancellationToken
        );
        EnsureSingleRowUpdated(affected, "save inventory receipt delivery success");

        if (
            !await transaction.TryCommitBeforeAsync(
                row.LeaseUntil!.Value,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken);
        }
        var updated = row with
        {
            DeliveryState = deliveredState,
            LeaseUntil = null,
            DeliveryFailureCode = null,
            UpdatedAt = nextUpdatedAt,
            ConcurrencyVersion = nextVersion,
        };
        return new ReceiptMutationResult(ReceiptMutationStatus.Updated, ToRecord(updated));
    }

    public async Task<ReceiptMutationResult> SaveDeliveryFailedAsync(
        Guid entryId,
        long fencingToken,
        string failureCode,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (
            !string.Equals(failureCode, DeliveryFailedCode, StringComparison.Ordinal)
            && !string.Equals(failureCode, DeliveryExceptionCode, StringComparison.Ordinal)
        )
        {
            throw new ArgumentException(
                "Delivery failure code must be 'delivery_failed' or 'delivery_exception'.",
                nameof(failureCode)
            );
        }

        if (!TryGetAuthorizedActorId(out var actorId) || entryId == Guid.Empty)
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        await using var scope = this.scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<BrewBotDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        EnsureCleanScope(dbContext, "save inventory receipt delivery failure");

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        EnsureActiveTransaction(dbContext, "save inventory receipt delivery failure");
        await EnsureReadCommittedAsync(dbContext, cancellationToken);

        var row = await LockOwnedRowForUpdateAsync(dbContext, entryId, actorId, cancellationToken);
        if (row is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(ReceiptMutationStatus.NotFound);
        }

        var nowUtc = this.GetUtcTimestampOrThrow();
        if (!CanSaveDeliveryOutcome(row, fencingToken, nowUtc))
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return new ReceiptMutationResult(
                ReceiptMutationStatus.StaleFencingToken,
                ToRecord(row)
            );
        }

        cancellationToken.ThrowIfCancellationRequested();
        var nextUpdatedAt = ClampUpdatedAt(nowUtc, row.UpdatedAt);
        var nextVersion = checked(row.ConcurrencyVersion + 1);
        const string failedState = "Failed";

        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE brew.inventory_receipt_journal
            SET delivery_state = {failedState},
                lease_until = NULL,
                delivery_failure_code = {failureCode},
                updated_at = {nextUpdatedAt},
                concurrency_version = {nextVersion}
            WHERE id = {entryId}
              AND user_id = {actorId}
              AND concurrency_version = {row.ConcurrencyVersion}
            """,
            cancellationToken
        );
        EnsureSingleRowUpdated(affected, "save inventory receipt delivery failure");

        if (
            !await transaction.TryCommitBeforeAsync(
                row.LeaseUntil!.Value,
                this.timeProvider,
                cancellationToken
            )
        )
        {
            return new ReceiptMutationResult(ReceiptMutationStatus.StaleFencingToken);
        }
        var updated = row with
        {
            DeliveryState = failedState,
            LeaseUntil = null,
            DeliveryFailureCode = failureCode,
            UpdatedAt = nextUpdatedAt,
            ConcurrencyVersion = nextVersion,
        };
        return new ReceiptMutationResult(ReceiptMutationStatus.Updated, ToRecord(updated));
    }

    internal static long[] ComputePrepareLockKeys(
        string botKey,
        string chatKey,
        long updateId,
        long telegramMessageId,
        string normalizedIdempotencyKey
    )
    {
        var updateResource = $"receipt-journal:update:{botKey.Length}:{botKey}:{updateId}";
        var messageResource =
            $"receipt-journal:message:{botKey.Length}:{botKey}:{chatKey.Length}:{chatKey}:{telegramMessageId}";
        var keyResource = $"receipt-journal:key:{normalizedIdempotencyKey}";

        return new[]
        {
            HashResourceToLockKey(updateResource),
            HashResourceToLockKey(messageResource),
            HashResourceToLockKey(keyResource),
        }
            .Distinct()
            .Order()
            .ToArray();
    }

    private static long HashResourceToLockKey(string resource)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(resource), hash);
        return BinaryPrimitives.ReadInt64BigEndian(hash[..8]);
    }

    private bool TryGetAuthorizedActorId(out Guid actorId)
    {
        actorId = this.actorContext.UserId;
        return actorId != Guid.Empty && this.actorContext.CanMutateDomain;
    }

    private bool IsActorStillAuthorized(Guid expectedActorId) =>
        this.actorContext.CanMutateDomain && this.actorContext.UserId == expectedActorId;

    private async Task<bool> ReverifyTelegramFenceAfterWaitAsync(
        TelegramInboxLockedRow lockedInboxRow,
        VerifiedTelegramBoundInbox verifiedInbox,
        Guid expectedActorId,
        ITelegramIdentityResolver identityResolver,
        CancellationToken cancellationToken
    )
    {
        if (!this.IsActorStillAuthorized(expectedActorId))
        {
            return false;
        }

        var stillValid = await TelegramInboxBoundVerification.TryReverifyIdentityAndFenceAsync(
            lockedInboxRow.Row,
            this.telegramFence!.BindReceipt,
            verifiedInbox.SenderUserId,
            verifiedInbox.VerifiedOwnerUserId,
            verifiedInbox.IdentityId,
            this.timeProvider,
            identityResolver,
            cancellationToken
        );
        return stillValid && this.IsActorStillAuthorized(expectedActorId);
    }

    private DateTimeOffset GetUtcTimestampOrThrow()
    {
        var rawNowUtc = this.timeProvider.GetUtcNow();
        if (rawNowUtc.Offset != TimeSpan.Zero)
        {
            throw new InvalidOperationException(
                "TimeProvider returned a non-UTC timestamp for inventory receipt journal."
            );
        }

        return TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc);
    }

    private static bool TryComputeClaimLease(
        DateTimeOffset nowUtc,
        DateTimeOffset previousUpdatedAt,
        out DateTimeOffset leaseUntil
    )
    {
        if (
            nowUtc < previousUpdatedAt
            || LeaseDuration.Ticks > DateTimeOffset.MaxValue.UtcTicks - nowUtc.UtcTicks
        )
        {
            leaseUntil = default;
            return false;
        }

        var rawTicks = checked(nowUtc.UtcTicks + LeaseDuration.Ticks);
        leaseUntil = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            new DateTimeOffset(rawTicks, TimeSpan.Zero)
        );
        return leaseUntil > nowUtc && leaseUntil - nowUtc == LeaseDuration;
    }

    private static DateTimeOffset ClampUpdatedAt(DateTimeOffset nowUtc, DateTimeOffset previous) =>
        nowUtc < previous ? previous : nowUtc;

    private static bool IsLeaseActive(DateTimeOffset? leaseUntil, DateTimeOffset nowUtc) =>
        leaseUntil.HasValue && leaseUntil.Value > nowUtc;

    private static bool CanSaveExecutionOutcome(
        JournalProjection row,
        long fencingToken,
        DateTimeOffset nowUtc
    )
    {
        if (fencingToken <= 0 || row.ConcurrencyVersion != fencingToken)
        {
            return false;
        }

        var executionState = ParseExecutionState(row.ExecutionState);
        var deliveryState = ParseDeliveryState(row.DeliveryState);
        return executionState == InventoryReceiptExecutionState.Executing
            && deliveryState == InventoryReceiptDeliveryState.NotReady
            && IsLeaseActive(row.LeaseUntil, nowUtc);
    }

    private static bool CanSaveDeliveryOutcome(
        JournalProjection row,
        long fencingToken,
        DateTimeOffset nowUtc
    )
    {
        if (fencingToken <= 0 || row.ConcurrencyVersion != fencingToken)
        {
            return false;
        }

        var executionState = ParseExecutionState(row.ExecutionState);
        var deliveryState = ParseDeliveryState(row.DeliveryState);
        return executionState == InventoryReceiptExecutionState.Succeeded
            && deliveryState == InventoryReceiptDeliveryState.Delivering
            && row.ReceiptResultJson is not null
            && IsLeaseActive(row.LeaseUntil, nowUtc);
    }

    private static async Task<JournalProjection?> LockOwnedRowForUpdateAsync(
        BrewBotDbContext dbContext,
        Guid entryId,
        Guid actorId,
        CancellationToken cancellationToken
    )
    {
        var rows = await dbContext
            .Database.SqlQuery<JournalProjection>(
                $"""
                SELECT
                    j.id AS "Id",
                    j.user_id AS "UserId",
                    j.bot_key AS "BotKey",
                    j.chat_key AS "ChatKey",
                    j.thread_key AS "ThreadKey",
                    j.primary_update_id AS "PrimaryUpdateId",
                    j.telegram_message_id AS "TelegramMessageId",
                    j.correlation_id AS "CorrelationId",
                    j.arguments_json::text AS "ArgumentsJson",
                    j.idempotency_key AS "IdempotencyKey",
                    j.execution_state AS "ExecutionState",
                    j.delivery_state AS "DeliveryState",
                    j.lease_until AS "LeaseUntil",
                    j.receipt_result_json::text AS "ReceiptResultJson",
                    j.command_error_json::text AS "CommandErrorJson",
                    j.delivery_failure_code AS "DeliveryFailureCode",
                    j.created_at AS "CreatedAt",
                    j.updated_at AS "UpdatedAt",
                    j.concurrency_version AS "ConcurrencyVersion"
                FROM brew.inventory_receipt_journal j
                WHERE j.id = {entryId}
                  AND j.user_id = {actorId}
                FOR UPDATE
                """
            )
            .ToListAsync(cancellationToken);

        if (rows.Count > 1)
        {
            throw new InvalidOperationException(
                "Unexpected row count when locking inventory receipt journal entry."
            );
        }

        return rows.Count == 1 ? rows[0] : null;
    }

    private static Task EnsureReadCommittedAsync(
        BrewBotDbContext dbContext,
        CancellationToken cancellationToken
    ) =>
        dbContext.Database.ExecuteSqlRawAsync(
            "SET TRANSACTION ISOLATION LEVEL READ COMMITTED",
            cancellationToken
        );

    private static void EnsureCleanScope(BrewBotDbContext dbContext, string operationDescription)
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when a database transaction is already active on the scoped DbContext."
            );
        }

        dbContext.ChangeTracker.DetectChanges();
        if (dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when the scoped DbContext has pending unsaved changes."
            );
        }
    }

    private static void EnsureActiveTransaction(
        BrewBotDbContext dbContext,
        string operationDescription
    )
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} without an active database transaction."
            );
        }
    }

    private static void EnsureSingleRowUpdated(int affected, string operationDescription)
    {
        if (affected != 1)
        {
            throw new InvalidOperationException(
                $"Unexpected affected row count ({affected}) when trying to {operationDescription}."
            );
        }
    }

    private static void ValidatePrepareInputs(
        InventoryReceiptIdentity identity,
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        out string normalizedKey
    )
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(arguments);
        ValidateCanonicalRoute(identity.Route, nameof(identity));

        if (identity.UpdateId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(identity), "UpdateId must be positive.");
        }

        if (identity.TelegramMessageId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(identity),
                "TelegramMessageId must be positive."
            );
        }

        if (identity.CorrelationId == Guid.Empty)
        {
            throw new ArgumentException("CorrelationId must be non-empty.", nameof(identity));
        }

        if (
            string.IsNullOrWhiteSpace(idempotencyKey)
            || idempotencyKey.Contains('\0', StringComparison.Ordinal)
        )
        {
            throw new ArgumentException(
                "IdempotencyKey must be non-blank and contain no NUL characters.",
                nameof(idempotencyKey)
            );
        }

        normalizedKey = idempotencyKey.Trim();
        var utf8Bytes = Encoding.UTF8.GetByteCount(normalizedKey);
        if (utf8Bytes is < 1 or > MaxIdempotencyKeyUtf8Bytes)
        {
            throw new ArgumentException(
                $"Normalized IdempotencyKey must be between 1 and {MaxIdempotencyKeyUtf8Bytes} UTF-8 bytes.",
                nameof(idempotencyKey)
            );
        }
    }

    private static void ValidateLookupInputs(InventoryReceiptRecoveryLookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ValidateCanonicalRoute(lookup.Route, nameof(lookup));

        if (lookup.UpdateId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lookup), "UpdateId must be positive.");
        }

        if (lookup.TelegramMessageId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lookup),
                "TelegramMessageId must be positive."
            );
        }
    }

    private static void ValidateCanonicalRoute(InventoryReceiptRoute? route, string paramName)
    {
        if (
            route is null
            || !IsCanonicalSegment(route.BotKey)
            || !IsCanonicalSegment(route.ChatKey)
            || (route.ThreadKey is not null && !IsCanonicalSegment(route.ThreadKey))
        )
        {
            throw new ArgumentException(
                "Route segments must be non-blank, trimmed, and contain no NUL characters.",
                paramName
            );
        }
    }

    private static bool IsCanonicalSegment(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && !value.Contains('\0', StringComparison.Ordinal)
        && value.Trim().Length == value.Length;

    private static InventoryReceiptRoute ToRoute(JournalProjection row) =>
        new(row.BotKey, row.ChatKey, row.ThreadKey);

    private static PreparedInventoryReceiptRecord ToRecord(JournalProjection row)
    {
        var arguments = InventoryReceiptJournalSerializer.DeserializeArguments(row.ArgumentsJson);
        var executionState = ParseExecutionState(row.ExecutionState);
        var deliveryState = ParseDeliveryState(row.DeliveryState);
        var receipt = row.ReceiptResultJson is null
            ? null
            : InventoryReceiptJournalSerializer.DeserializeReceiptResult(row.ReceiptResultJson);
        var error = row.CommandErrorJson is null
            ? null
            : InventoryReceiptJournalSerializer.DeserializeCommandError(row.CommandErrorJson);

        return new PreparedInventoryReceiptRecord(
            EntryId: row.Id,
            OwnerUserId: row.UserId,
            TrustedRoute: ToRoute(row),
            PrimaryUpdateId: row.PrimaryUpdateId,
            TelegramMessageId: row.TelegramMessageId,
            CorrelationId: row.CorrelationId,
            Arguments: arguments,
            IdempotencyKey: row.IdempotencyKey,
            ExecutionState: executionState,
            DeliveryState: deliveryState,
            Version: row.ConcurrencyVersion,
            ReceiptResult: receipt,
            CommandError: error
        );
    }

    private static InventoryReceiptExecutionState ParseExecutionState(string value) =>
        value switch
        {
            "Prepared" => InventoryReceiptExecutionState.Prepared,
            "Executing" => InventoryReceiptExecutionState.Executing,
            "CommitOutcomeUnknown" => InventoryReceiptExecutionState.CommitOutcomeUnknown,
            "Succeeded" => InventoryReceiptExecutionState.Succeeded,
            "Failed" => InventoryReceiptExecutionState.Failed,
            _ => throw new InvalidOperationException(
                $"Persisted execution_state '{value}' is invalid."
            ),
        };

    private static InventoryReceiptDeliveryState ParseDeliveryState(string value) =>
        value switch
        {
            "NotReady" => InventoryReceiptDeliveryState.NotReady,
            "Pending" => InventoryReceiptDeliveryState.Pending,
            "Delivering" => InventoryReceiptDeliveryState.Delivering,
            "Failed" => InventoryReceiptDeliveryState.Failed,
            "Delivered" => InventoryReceiptDeliveryState.Delivered,
            _ => throw new InvalidOperationException(
                $"Persisted delivery_state '{value}' is invalid."
            ),
        };

    private sealed record JournalProjection(
        Guid Id,
        Guid UserId,
        string BotKey,
        string ChatKey,
        string? ThreadKey,
        long PrimaryUpdateId,
        long TelegramMessageId,
        Guid CorrelationId,
        string ArgumentsJson,
        string IdempotencyKey,
        string ExecutionState,
        string DeliveryState,
        DateTimeOffset? LeaseUntil,
        string? ReceiptResultJson,
        string? CommandErrorJson,
        string? DeliveryFailureCode,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    private sealed record JournalMatchProjection(
        string MatchKind,
        Guid Id,
        Guid UserId,
        string BotKey,
        string ChatKey,
        string? ThreadKey,
        long PrimaryUpdateId,
        long TelegramMessageId,
        Guid CorrelationId,
        string ArgumentsJson,
        string IdempotencyKey,
        string ExecutionState,
        string DeliveryState,
        DateTimeOffset? LeaseUntil,
        string? ReceiptResultJson,
        string? CommandErrorJson,
        string? DeliveryFailureCode,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    )
    {
        public JournalProjection ToProjection() =>
            new(
                Id,
                UserId,
                BotKey,
                ChatKey,
                ThreadKey,
                PrimaryUpdateId,
                TelegramMessageId,
                CorrelationId,
                ArgumentsJson,
                IdempotencyKey,
                ExecutionState,
                DeliveryState,
                LeaseUntil,
                ReceiptResultJson,
                CommandErrorJson,
                DeliveryFailureCode,
                CreatedAt,
                UpdatedAt,
                ConcurrencyVersion
            );
    }
}
