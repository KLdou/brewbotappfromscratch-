using System.Globalization;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramReplyDeliveryStore : ITelegramReplyDeliveryStore
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramIdentityResolver identityResolver;

    public TelegramReplyDeliveryStore(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider,
        ITelegramIdentityResolver identityResolver
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        this.identityResolver =
            identityResolver ?? throw new ArgumentNullException(nameof(identityResolver));
    }

    public async Task<TelegramReplyDeliveryLeaseFence?> TryClaimAsync(
        string botKey,
        Guid messageId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default
    )
    {
        TelegramReplyDeliveryStore.ValidateClaimArguments(botKey, messageId, leaseDuration);
        cancellationToken.ThrowIfCancellationRequested();

        // Fail closed before opening a transaction if the requested lease duration would overflow UTC bounds.
        var initialNowUtc = this.timeProvider.GetUtcNow();
        if (initialNowUtc.Offset != TimeSpan.Zero)
        {
            return null;
        }

        _ = TelegramReplyDeliveryStore.ComputeCheckedLeaseUntilUtc(
            TelegramInboxLockedRow.TruncateToPostgresMicroseconds(initialNowUtc),
            leaseDuration
        );

        this.EnsureCleanDeliveryScope(messageId, "claim delivery");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "claim delivery");

        var verifiedSource = await this.LockAndVerifySourceAsync(
            botKey,
            messageId,
            cancellationToken
        );
        if (verifiedSource is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var outboxRow = await this.LoadOutboxForUpdateAsync(
            verifiedSource.OwnerUserId,
            messageId,
            cancellationToken
        );
        if (outboxRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        try
        {
            if (
                !TelegramReplySourceValidation.TryMapOutboxState(
                    outboxRow,
                    verifiedSource.OwnerUserId,
                    messageId,
                    out var currentState
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var rawNowUtc = this.timeProvider.GetUtcNow();
            if (rawNowUtc.Offset != TimeSpan.Zero)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            var claimNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc);
            if (
                !TelegramReplyDeliveryStore.TryComputeCheckedLeaseUntilUtc(
                    claimNowUtc,
                    leaseDuration,
                    out var leaseUntilUtc
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            var leaseToken = Guid.NewGuid();
            if (
                !TelegramReplyDeliveryTransitions.TryClaim(
                    currentState,
                    leaseToken,
                    claimNowUtc,
                    leaseUntilUtc,
                    out var updatedState,
                    out var fence
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            TelegramReplyDeliveryStore.ApplyOutboxTransition(outboxRow, updatedState);
            this.dbContext.ChangeTracker.DetectChanges();
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                var committed = await transaction.TryCommitBeforeAsync(
                    fence.LeaseUntil,
                    this.timeProvider,
                    cancellationToken
                );
                return committed ? fence : null;
            }
        }
        finally
        {
            this.DetachEntity(outboxRow);
        }
    }

    public async Task<TelegramReplyDeliveryReadResult> ReadForSendAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramReplySourceValidation.IsValidDeliveryFence(fence))
        {
            return TelegramReplyDeliveryStore.Unavailable();
        }

        this.EnsureCleanDeliveryScope(fence.MessageId, "read delivery");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "read delivery");

        var revalidated = await this.LockAndRevalidateWithAccessAsync(
            botKey,
            fence,
            cancellationToken
        );
        if (revalidated is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return TelegramReplyDeliveryStore.Unavailable();
        }

        var outboxRow = await this.LoadOutboxForShareSnapshotAsync(
            revalidated.OwnerUserId,
            fence.MessageId,
            cancellationToken
        );
        if (
            outboxRow is null
            || !this.HasLiveClaimedFence(outboxRow, revalidated.OwnerUserId, fence)
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return TelegramReplyDeliveryStore.Unavailable();
        }

        var resolverLink = await this.identityResolver.ResolveAsync(
            revalidated.SenderUserId,
            cancellationToken
        );

        await transaction.RollbackCleanAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.IsFenceLiveNow(fence))
        {
            return TelegramReplyDeliveryStore.Unavailable();
        }

        if (revalidated.AccessStatus == TelegramReplyDeliveryAccessStatus.PermanentDenial)
        {
            if (resolverLink is not null && resolverLink.UserId == revalidated.OwnerUserId)
            {
                return TelegramReplyDeliveryStore.Unavailable();
            }

            return new TelegramReplyDeliveryReadResult(
                TelegramReplyDeliveryReadStatus.AccessLost,
                Snapshot: null
            );
        }

        // Do not equate a null or mismatched resolver result alone with permanent denial.
        if (
            resolverLink is null
            || !revalidated.MatchedIdentityId.HasValue
            || resolverLink.UserId != revalidated.OwnerUserId
            || resolverLink.IdentityId != revalidated.MatchedIdentityId.Value
        )
        {
            return TelegramReplyDeliveryStore.Unavailable();
        }

        var snapshot = new TelegramReplyDeliverySnapshot(
            botKey,
            fence,
            revalidated.InboxId,
            revalidated.ChatId,
            revalidated.SenderUserId,
            outboxRow.PlainText
        );
        return new TelegramReplyDeliveryReadResult(TelegramReplyDeliveryReadStatus.Ready, snapshot);
    }

    public async Task<bool> TrySuppressAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramReplySourceValidation.IsValidDeliveryFence(fence))
        {
            return false;
        }

        this.EnsureCleanDeliveryScope(fence.MessageId, "suppress delivery");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "suppress delivery");

        var revalidated = await this.LockAndRevalidateWithAccessAsync(
            botKey,
            fence,
            cancellationToken
        );
        if (
            revalidated is null
            || revalidated.AccessStatus != TelegramReplyDeliveryAccessStatus.PermanentDenial
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var outboxRow = await this.LoadOutboxForUpdateAsync(
            revalidated.OwnerUserId,
            fence.MessageId,
            cancellationToken
        );
        if (outboxRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        try
        {
            if (
                !TelegramReplySourceValidation.TryMapOutboxState(
                    outboxRow,
                    revalidated.OwnerUserId,
                    fence.MessageId,
                    out var currentState
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            var resolverLink = await this.identityResolver.ResolveAsync(
                revalidated.SenderUserId,
                cancellationToken
            );
            if (resolverLink is not null && resolverLink.UserId == revalidated.OwnerUserId)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var rawNowUtc = this.timeProvider.GetUtcNow();
            if (rawNowUtc.Offset != TimeSpan.Zero)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            var suppressNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc);
            if (
                currentState.LeaseUntil is not { } verifiedLeaseUntil
                || !TelegramReplyDeliveryTransitions.TrySuppress(
                    currentState,
                    fence,
                    suppressNowUtc,
                    out var updatedState
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            TelegramReplyDeliveryStore.ApplyOutboxTransition(outboxRow, updatedState);
            this.dbContext.ChangeTracker.DetectChanges();
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                return await transaction.TryCommitBeforeAsync(
                    verifiedLeaseUntil,
                    this.timeProvider,
                    cancellationToken
                );
            }
        }
        finally
        {
            this.DetachEntity(outboxRow);
        }
    }

    public async Task<bool> TryMarkSentAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        long telegramMessageId,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (telegramMessageId <= 0L || !TelegramReplySourceValidation.IsValidDeliveryFence(fence))
        {
            return false;
        }

        this.EnsureCleanDeliveryScope(fence.MessageId, "mark delivery sent");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "mark delivery sent");

        // Sent acknowledges an actual send; do not recheck mutable user/identity/allowlist/archive state.
        var verifiedSource = await this.LockAndVerifySourceAsync(
            botKey,
            fence.MessageId,
            cancellationToken
        );
        if (verifiedSource is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var outboxRow = await this.LoadOutboxForUpdateAsync(
            verifiedSource.OwnerUserId,
            fence.MessageId,
            cancellationToken
        );
        if (outboxRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        ConversationMessageRow? assistantMessage = null;
        try
        {
            if (
                !TelegramReplySourceValidation.TryMapOutboxState(
                    outboxRow,
                    verifiedSource.OwnerUserId,
                    fence.MessageId,
                    out var currentState
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var rawNowUtc = this.timeProvider.GetUtcNow();
            if (rawNowUtc.Offset != TimeSpan.Zero)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            var sentNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc);
            if (
                currentState.LeaseUntil is not { } verifiedLeaseUntil
                || !TelegramReplyDeliveryTransitions.TryMarkSent(
                    currentState,
                    fence,
                    telegramMessageId,
                    sentNowUtc,
                    out var updatedState
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            if (outboxRow.ReceiptJournalId.HasValue)
            {
                var linkedJournalId = outboxRow.ReceiptJournalId.Value;
                if (linkedJournalId == Guid.Empty)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return false;
                }

                var journalRows = await this
                    .dbContext.Database.SqlQuery<TelegramReceiptJournalLinkRow>(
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
                            j.execution_state AS "ExecutionState",
                            j.delivery_state AS "DeliveryState",
                            j.lease_until AS "LeaseUntil",
                            j.receipt_result_json::text AS "ReceiptResultJson",
                            j.command_error_json::text AS "CommandErrorJson",
                            j.delivery_failure_code AS "DeliveryFailureCode",
                            j.created_at AS "CreatedAt",
                            j.updated_at AS "UpdatedAt",
                            j.concurrency_version AS "ConcurrencyVersion"
                        FROM brew.inventory_receipt_journal AS j
                        WHERE j.id = {linkedJournalId}
                          AND j.user_id = {verifiedSource.OwnerUserId}
                        LIMIT 2
                        FOR UPDATE
                        """
                    )
                    .ToListAsync(cancellationToken);
                if (
                    journalRows.Count != 1
                    || !TelegramReplySourceValidation.IsMatchingLinkedReceiptForAck(
                        botKey,
                        verifiedSource.OwnerUserId,
                        verifiedSource.InboxId,
                        verifiedSource.ChatId,
                        verifiedSource.SourceUpdateId,
                        verifiedSource.SourceTelegramMessageId,
                        linkedJournalId,
                        journalRows[0]
                    )
                )
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return false;
                }

                var journalRow = journalRows[0];
                var journalUpdatedAt = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
                    updatedState.UpdatedAt < journalRow.UpdatedAt
                        ? journalRow.UpdatedAt
                        : updatedState.UpdatedAt
                );
                var journalNextVersion = checked(journalRow.ConcurrencyVersion + 1L);

                cancellationToken.ThrowIfCancellationRequested();

                var journalAffected = await this.dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE brew.inventory_receipt_journal
                    SET delivery_state = {TelegramReplySourceValidation.ReceiptDeliveredDeliveryState},
                        lease_until = NULL,
                        delivery_failure_code = NULL,
                        updated_at = {journalUpdatedAt},
                        concurrency_version = {journalNextVersion}
                    WHERE id = {linkedJournalId}
                      AND user_id = {verifiedSource.OwnerUserId}
                      AND execution_state = {TelegramReplySourceValidation.ReceiptSucceededState}
                      AND delivery_state = {TelegramReplySourceValidation.ReceiptPendingDeliveryState}
                      AND concurrency_version = {journalRow.ConcurrencyVersion}
                    """,
                    cancellationToken
                );
                if (journalAffected != 1)
                {
                    await transaction.RollbackCleanAsync(cancellationToken);
                    return false;
                }
            }

            TelegramReplyDeliveryStore.ApplyOutboxTransition(outboxRow, updatedState);
            assistantMessage = new ConversationMessageRow
            {
                Id = Guid.NewGuid(),
                UserId = verifiedSource.OwnerUserId,
                ConversationId = verifiedSource.ConversationId,
                InboxId = null,
                Role = TelegramReplySourceValidation.AssistantRole,
                Kind = TelegramReplySourceValidation.ExpectedTextKind,
                Text = outboxRow.PlainText,
                RawTranscript = null,
                RawTranscriptExpiresAt = null,
                BotKey = botKey,
                ChatId = verifiedSource.ChatId,
                TelegramMessageId = telegramMessageId,
                BrewPlanId = null,
                BrewSessionId = null,
                CreatedAt = updatedState.UpdatedAt,
            };

            this.dbContext.Set<ConversationMessageRow>().Add(assistantMessage);
            this.dbContext.ChangeTracker.DetectChanges();
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                return await transaction.TryCommitBeforeAsync(
                    verifiedLeaseUntil,
                    this.timeProvider,
                    cancellationToken
                );
            }
        }
        finally
        {
            if (assistantMessage is not null)
            {
                this.DetachEntity(assistantMessage);
            }

            this.DetachEntity(outboxRow);
        }
    }

    public async Task<bool> TryReleaseForRetryAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramReplySourceValidation.IsValidDeliveryFence(fence))
        {
            return false;
        }

        this.EnsureCleanDeliveryScope(fence.MessageId, "release delivery");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "release delivery");

        var verifiedSource = await this.LockAndVerifySourceAsync(
            botKey,
            fence.MessageId,
            cancellationToken
        );
        if (verifiedSource is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var outboxRow = await this.LoadOutboxForUpdateAsync(
            verifiedSource.OwnerUserId,
            fence.MessageId,
            cancellationToken
        );
        if (outboxRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        try
        {
            if (
                !TelegramReplySourceValidation.TryMapOutboxState(
                    outboxRow,
                    verifiedSource.OwnerUserId,
                    fence.MessageId,
                    out var currentState
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();

            var rawNowUtc = this.timeProvider.GetUtcNow();
            if (rawNowUtc.Offset != TimeSpan.Zero)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            var releaseNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc);
            if (
                currentState.LeaseUntil is not { } verifiedLeaseUntil
                || !TelegramReplyDeliveryTransitions.TryReleaseForRetry(
                    currentState,
                    fence,
                    releaseNowUtc,
                    out var updatedState
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            TelegramReplyDeliveryStore.ApplyOutboxTransition(outboxRow, updatedState);
            this.dbContext.ChangeTracker.DetectChanges();
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                return await transaction.TryCommitBeforeAsync(
                    verifiedLeaseUntil,
                    this.timeProvider,
                    cancellationToken
                );
            }
        }
        finally
        {
            this.DetachEntity(outboxRow);
        }
    }

    private async Task<VerifiedDeliverySource?> LockAndVerifySourceAsync(
        string botKey,
        Guid messageId,
        CancellationToken cancellationToken
    )
    {
        var candidate = await this.LookupSourceInboxSnapshotAsync(
            botKey,
            messageId,
            cancellationToken
        );
        if (candidate is null)
        {
            return null;
        }

        var inbox = await this.LockAndVerifySourceInboxAsync(
            botKey,
            candidate.InboxId,
            cancellationToken
        );
        if (inbox is null)
        {
            return null;
        }

        var conversationId = await this.LockAndVerifyConversationAsync(
            botKey,
            candidate.ConversationId,
            inbox.OwnerUserId,
            inbox.ChatId,
            requiredIdentityId: null,
            requireActiveConversation: false,
            cancellationToken
        );
        if (!conversationId.HasValue)
        {
            return null;
        }

        var message = await this.LockAndVerifySourceMessageAsync(
            botKey,
            messageId,
            conversationId.Value,
            inbox,
            cancellationToken
        );
        if (message is null)
        {
            return null;
        }

        return new VerifiedDeliverySource(
            inbox.InboxId,
            inbox.OwnerUserId,
            inbox.SenderUserId,
            inbox.ChatId,
            conversationId.Value,
            inbox.UpdateId,
            inbox.TelegramMessageId
        );
    }

    private async Task<RevalidatedDeliveryContext?> LockAndRevalidateWithAccessAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        CancellationToken cancellationToken
    )
    {
        var candidate = await this.LookupSourceInboxSnapshotAsync(
            botKey,
            fence.MessageId,
            cancellationToken
        );
        if (candidate is null)
        {
            return null;
        }

        // Canonical lock order matching staging: inbox -> app_user -> user_identity -> telegram_access -> conversation -> conversation_message -> outbox.
        var inbox = await this.LockAndVerifySourceInboxAsync(
            botKey,
            candidate.InboxId,
            cancellationToken
        );
        if (inbox is null)
        {
            return null;
        }

        var users = await this
            .dbContext.Database.SqlQuery<TelegramReplyUserLockRow>(
                $"""
                SELECT
                    id AS "UserId",
                    archived_at AS "ArchivedAt"
                FROM brew.app_user
                WHERE id = {inbox.OwnerUserId}
                ORDER BY id
                LIMIT 2
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        var externalUserId = inbox.SenderUserId.ToString(CultureInfo.InvariantCulture);
        var activeIdentities = await this
            .dbContext.Database.SqlQuery<TelegramReplyIdentityLockRow>(
                $"""
                SELECT
                    id AS "IdentityId",
                    user_id AS "UserId"
                FROM brew.user_identity
                WHERE provider = {TelegramIdentityReadRepository.TelegramProvider}
                  AND external_user_id = {externalUserId}
                  AND archived_at IS NULL
                ORDER BY id
                LIMIT 2
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        var accessRows = await this
            .dbContext.Database.SqlQuery<TelegramReplyAccessLockRow>(
                $"""
                SELECT
                    id AS "AccessId",
                    allowed AS "Allowed"
                FROM brew.telegram_access
                WHERE telegram_user_id = {inbox.SenderUserId}
                ORDER BY id
                LIMIT 2
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        var accessStatus = TelegramReplySourceValidation.ClassifyDeliveryAccess(
            inbox.OwnerUserId,
            users,
            activeIdentities,
            accessRows,
            out var matchedIdentityId
        );
        if (accessStatus == TelegramReplyDeliveryAccessStatus.Unavailable)
        {
            return null;
        }

        var requireActiveConversation = accessStatus == TelegramReplyDeliveryAccessStatus.Allowed;
        var conversationId = await this.LockAndVerifyConversationAsync(
            botKey,
            candidate.ConversationId,
            inbox.OwnerUserId,
            inbox.ChatId,
            requireActiveConversation ? matchedIdentityId : null,
            requireActiveConversation,
            cancellationToken
        );
        if (!conversationId.HasValue)
        {
            return null;
        }

        var message = await this.LockAndVerifySourceMessageAsync(
            botKey,
            fence.MessageId,
            conversationId.Value,
            inbox,
            cancellationToken
        );
        if (message is null)
        {
            return null;
        }

        return new RevalidatedDeliveryContext(
            inbox.InboxId,
            inbox.OwnerUserId,
            inbox.SenderUserId,
            inbox.ChatId,
            conversationId.Value,
            accessStatus,
            matchedIdentityId
        );
    }

    private async Task<SourceLookupRow?> LookupSourceInboxSnapshotAsync(
        string botKey,
        Guid messageId,
        CancellationToken cancellationToken
    )
    {
        // Unlocked snapshot read to obtain the original inbox id before acquiring inbox as the first row lock.
        var rows = await this
            .dbContext.Database.SqlQuery<SourceLookupRow>(
                $"""
                SELECT
                    m.inbox_id AS "InboxId",
                    m.conversation_id AS "ConversationId"
                FROM brew.conversation_message AS m
                WHERE m.id = {messageId}
                  AND m.role = {TelegramReplySourceValidation.ExpectedUserRole}
                  AND m.kind = {TelegramReplySourceValidation.ExpectedTextKind}
                  AND m.bot_key = {botKey}
                  AND m.inbox_id IS NOT NULL
                LIMIT 2
                """
            )
            .ToListAsync(cancellationToken);

        if (
            rows.Count != 1
            || rows[0].InboxId == Guid.Empty
            || rows[0].ConversationId == Guid.Empty
        )
        {
            return null;
        }

        return rows[0];
    }

    private async Task<LockedVerifiedInbox?> LockAndVerifySourceInboxAsync(
        string botKey,
        Guid inboxId,
        CancellationToken cancellationToken
    )
    {
        var inboxRows = await this
            .dbContext.Database.SqlQuery<TelegramReplySourceInboxRow>(
                $"""
                SELECT
                    id AS "InboxId",
                    bot_key AS "BotKey",
                    update_id AS "UpdateId",
                    telegram_user_id AS "TelegramUserId",
                    verified_user_id AS "VerifiedUserId",
                    chat_id AS "ChatId",
                    status AS "Status",
                    raw_update::text AS "RawUpdateJson",
                    lease_owner AS "LeaseOwner",
                    lease_until AS "LeaseUntil",
                    attempts AS "Attempts",
                    error_code AS "ErrorCode",
                    concurrency_version AS "ConcurrencyVersion"
                FROM brew.telegram_inbox
                WHERE id = {inboxId}
                  AND bot_key = {botKey}
                LIMIT 2
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        if (
            inboxRows.Count != 1
            || !TelegramReplySourceValidation.IsValidSourceInboxRow(
                botKey,
                inboxId,
                inboxRows[0],
                out var decodedTelegramMessageId,
                out var decodedText
            )
        )
        {
            return null;
        }

        var row = inboxRows[0];
        return new LockedVerifiedInbox(
            row.InboxId,
            row.VerifiedUserId!.Value,
            row.TelegramUserId!.Value,
            row.ChatId!.Value,
            row.UpdateId,
            decodedTelegramMessageId,
            decodedText
        );
    }

    private async Task<Guid?> LockAndVerifyConversationAsync(
        string botKey,
        Guid conversationId,
        Guid ownerUserId,
        long privateChatId,
        Guid? requiredIdentityId,
        bool requireActiveConversation,
        CancellationToken cancellationToken
    )
    {
        var rows = await this
            .dbContext.Database.SqlQuery<ConversationLockRow>(
                $"""
                SELECT
                    c.id AS "ConversationId",
                    c.identity_id AS "IdentityId",
                    c.archived_at AS "ArchivedAt",
                    EXISTS (
                        SELECT 1
                        FROM brew.conversation_message AS other_msg
                        WHERE other_msg.user_id = c.user_id
                          AND other_msg.conversation_id = c.id
                          AND other_msg.role = 'User'
                          AND (
                              other_msg.bot_key IS DISTINCT FROM {botKey}
                              OR other_msg.chat_id IS DISTINCT FROM {privateChatId}
                          )
                    ) AS "HasOtherUserHistory"
                FROM brew.conversation AS c
                WHERE c.id = {conversationId}
                  AND c.user_id = {ownerUserId}
                LIMIT 2
                FOR SHARE OF c
                """
            )
            .ToListAsync(cancellationToken);

        if (rows.Count != 1)
        {
            return null;
        }

        var row = rows[0];
        if (
            !TelegramReplySourceValidation.IsMatchingPrivateConversation(
                conversationId,
                new TelegramReplyConversationLockRow
                {
                    ConversationId = row.ConversationId,
                    HasOtherUserHistory = row.HasOtherUserHistory,
                }
            )
        )
        {
            return null;
        }

        if (requireActiveConversation && row.ArchivedAt.HasValue)
        {
            return null;
        }

        if (requiredIdentityId.HasValue && row.IdentityId != requiredIdentityId.Value)
        {
            return null;
        }

        return row.ConversationId;
    }

    private async Task<TelegramReplySourceMessageRow?> LockAndVerifySourceMessageAsync(
        string botKey,
        Guid messageId,
        Guid conversationId,
        LockedVerifiedInbox inbox,
        CancellationToken cancellationToken
    )
    {
        var messageRows = await this
            .dbContext.Database.SqlQuery<TelegramReplySourceMessageRow>(
                $"""
                SELECT
                    m.id AS "MessageId",
                    m.conversation_id AS "ConversationId",
                    m.user_id AS "UserId",
                    m.inbox_id AS "InboxId",
                    m.role AS "Role",
                    m.kind AS "Kind",
                    m.bot_key AS "BotKey",
                    m.chat_id AS "ChatId",
                    m.telegram_message_id AS "TelegramMessageId",
                    m.text AS "Text"
                FROM brew.conversation_message AS m
                WHERE m.id = {messageId}
                  AND m.conversation_id = {conversationId}
                  AND m.user_id = {inbox.OwnerUserId}
                LIMIT 2
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        if (
            messageRows.Count != 1
            || !TelegramReplySourceValidation.IsMatchingDeliverySourceMessage(
                botKey,
                messageId,
                inbox.InboxId,
                inbox.OwnerUserId,
                inbox.ChatId,
                inbox.TelegramMessageId,
                inbox.Text,
                messageRows[0]
            )
        )
        {
            return null;
        }

        return messageRows[0];
    }

    private async Task<TelegramReplyOutboxRow?> LoadOutboxForShareSnapshotAsync(
        Guid ownerUserId,
        Guid messageId,
        CancellationToken cancellationToken
    )
    {
        var rows = await this
            .dbContext.Set<TelegramReplyOutboxRow>()
            .FromSqlInterpolated(
                $"""
                SELECT
                    id,
                    user_id,
                    message_id,
                    plain_text,
                    status,
                    attempts,
                    lease_token,
                    lease_until,
                    sent_telegram_message_id,
                    created_at,
                    updated_at,
                    concurrency_version,
                    receipt_journal_id
                FROM brew.telegram_reply_outbox
                WHERE message_id = {messageId}
                  AND user_id = {ownerUserId}
                FOR SHARE
                """
            )
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return rows.Count == 1 ? rows[0] : null;
    }

    private async Task<TelegramReplyOutboxRow?> LoadOutboxForUpdateAsync(
        Guid ownerUserId,
        Guid messageId,
        CancellationToken cancellationToken
    )
    {
        var rows = await this
            .dbContext.Set<TelegramReplyOutboxRow>()
            .FromSqlInterpolated(
                $"""
                SELECT
                    id,
                    user_id,
                    message_id,
                    plain_text,
                    status,
                    attempts,
                    lease_token,
                    lease_until,
                    sent_telegram_message_id,
                    created_at,
                    updated_at,
                    concurrency_version,
                    receipt_journal_id
                FROM brew.telegram_reply_outbox
                WHERE message_id = {messageId}
                  AND user_id = {ownerUserId}
                FOR UPDATE
                """
            )
            .AsTracking()
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return null;
        }

        if (rows.Count > 1)
        {
            foreach (var row in rows)
            {
                this.DetachEntity(row);
            }

            throw new InvalidOperationException(
                "Unexpected multiple Telegram reply outbox rows matched the target message."
            );
        }

        return rows[0];
    }

    private bool HasLiveClaimedFence(
        TelegramReplyOutboxRow outboxRow,
        Guid expectedOwnerUserId,
        TelegramReplyDeliveryLeaseFence fence
    )
    {
        if (
            !TelegramReplySourceValidation.TryMapOutboxState(
                outboxRow,
                expectedOwnerUserId,
                fence.MessageId,
                out var state
            )
            || state.Status != TelegramReplyDeliveryStatus.Claimed
            || state.Version != fence.Version
            || state.LeaseToken != fence.LeaseToken
            || !state.LeaseUntil.HasValue
        )
        {
            return false;
        }

        if (state.LeaseUntil.Value != fence.LeaseUntil)
        {
            return false;
        }

        var rawNowUtc = this.timeProvider.GetUtcNow();
        if (rawNowUtc.Offset != TimeSpan.Zero)
        {
            return false;
        }

        var nowMicros = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc);
        return nowMicros >= state.UpdatedAt && nowMicros < state.LeaseUntil.Value;
    }

    private bool IsFenceLiveNow(TelegramReplyDeliveryLeaseFence fence)
    {
        var rawNowUtc = this.timeProvider.GetUtcNow();
        if (rawNowUtc.Offset != TimeSpan.Zero)
        {
            return false;
        }

        return TelegramInboxLockedRow.TruncateToPostgresMicroseconds(rawNowUtc) < fence.LeaseUntil;
    }

    private void EnsureCleanDeliveryScope(Guid messageId, string operationDescription)
    {
        if (this.dbContext.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when a database transaction is already active on the scoped DbContext."
            );
        }

        this.dbContext.ChangeTracker.DetectChanges();
        if (this.dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when the scoped DbContext has pending unsaved changes."
            );
        }

        if (
            this
                .dbContext.ChangeTracker.Entries<TelegramReplyOutboxRow>()
                .Any(entry => entry.Entity.MessageId == messageId)
        )
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when the target reply outbox message is already tracked by the scoped DbContext."
            );
        }

        if (
            this
                .dbContext.ChangeTracker.Entries<ConversationMessageRow>()
                .Any(entry => entry.Entity.Id == messageId)
        )
        {
            throw new InvalidOperationException(
                $"Cannot {operationDescription} when the target conversation message is already tracked by the scoped DbContext."
            );
        }
    }

    private void DetachEntity<TEntity>(TEntity entity)
        where TEntity : class
    {
        try
        {
            var entry = this.dbContext.Entry(entity);
            if (entry.State != EntityState.Detached)
            {
                entry.State = EntityState.Detached;
            }
        }
        catch (ObjectDisposedException)
        {
            // Do not mask an in-flight exception if the DbContext was already disposed.
        }
    }

    private static void ApplyOutboxTransition(
        TelegramReplyOutboxRow row,
        TelegramReplyDeliveryState updatedState
    )
    {
        row.Status = updatedState.Status.ToString();
        row.Attempts = updatedState.Attempts;
        row.LeaseToken = updatedState.LeaseToken;
        row.LeaseUntil = updatedState.LeaseUntil;
        row.SentTelegramMessageId = updatedState.SentTelegramMessageId;
        row.UpdatedAt = updatedState.UpdatedAt;
        row.ConcurrencyVersion = updatedState.Version;
    }

    private static TelegramReplyDeliveryReadResult Unavailable() =>
        new(TelegramReplyDeliveryReadStatus.Unavailable, Snapshot: null);

    private static void ValidateClaimArguments(
        string botKey,
        Guid messageId,
        TimeSpan leaseDuration
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));

        if (messageId == Guid.Empty)
        {
            throw new ArgumentException("MessageId must not be empty.", nameof(messageId));
        }

        if (leaseDuration.Ticks < TelegramInboxLockedRow.PostgresMicrosecondTicks)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "LeaseDuration must be positive and at least one microsecond."
            );
        }
    }

    private static DateTimeOffset ComputeCheckedLeaseUntilUtc(
        DateTimeOffset normalizedNowUtc,
        TimeSpan leaseDuration
    )
    {
        if (
            !TelegramReplyDeliveryStore.TryComputeCheckedLeaseUntilUtc(
                normalizedNowUtc,
                leaseDuration,
                out var leaseUntilUtc
            )
        )
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "LeaseDuration exceeds the maximum representable UTC timestamp."
            );
        }

        return leaseUntilUtc;
    }

    private static bool TryComputeCheckedLeaseUntilUtc(
        DateTimeOffset normalizedNowUtc,
        TimeSpan leaseDuration,
        out DateTimeOffset leaseUntilUtc
    )
    {
        var remainingTicks = DateTimeOffset.MaxValue.UtcTicks - normalizedNowUtc.UtcTicks;
        if (leaseDuration.Ticks > remainingTicks)
        {
            leaseUntilUtc = default;
            return false;
        }

        var rawTicks = checked(normalizedNowUtc.UtcTicks + leaseDuration.Ticks);
        leaseUntilUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            new DateTimeOffset(rawTicks, TimeSpan.Zero)
        );
        return leaseUntilUtc > normalizedNowUtc;
    }

    private sealed class SourceLookupRow
    {
        public Guid InboxId { get; init; }
        public Guid ConversationId { get; init; }
    }

    private sealed class ConversationLockRow
    {
        public Guid ConversationId { get; init; }
        public Guid IdentityId { get; init; }
        public DateTimeOffset? ArchivedAt { get; init; }
        public bool HasOtherUserHistory { get; init; }
    }

    private sealed record LockedVerifiedInbox(
        Guid InboxId,
        Guid OwnerUserId,
        long SenderUserId,
        long ChatId,
        long UpdateId,
        long TelegramMessageId,
        string Text
    );

    private sealed record VerifiedDeliverySource(
        Guid InboxId,
        Guid OwnerUserId,
        long SenderUserId,
        long ChatId,
        Guid ConversationId,
        long SourceUpdateId,
        long SourceTelegramMessageId
    );

    private sealed record RevalidatedDeliveryContext(
        Guid InboxId,
        Guid OwnerUserId,
        long SenderUserId,
        long ChatId,
        Guid ConversationId,
        TelegramReplyDeliveryAccessStatus AccessStatus,
        Guid? MatchedIdentityId
    );
}
