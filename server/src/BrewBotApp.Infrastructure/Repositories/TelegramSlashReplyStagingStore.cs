using System.Globalization;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramSlashReplyStagingStore : ITelegramSlashReplyStagingStore
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramIdentityResolver identityResolver;

    public TelegramSlashReplyStagingStore(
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

    public Task<bool> TryStageAsync(
        string botKey,
        TelegramInboxBindReceipt bindReceipt,
        TelegramConversationAppendReceipt appendReceipt,
        string plainText,
        CancellationToken cancellationToken = default
    ) =>
        this.TryStageCoreAsync(
            botKey,
            bindReceipt,
            appendReceipt,
            plainText,
            receiptEntryId: null,
            cancellationToken
        );

    internal Task<bool> TryStageReceiptAsync(
        string botKey,
        TelegramInboxBindReceipt bindReceipt,
        TelegramConversationAppendReceipt appendReceipt,
        string plainText,
        Guid receiptEntryId,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (receiptEntryId == Guid.Empty)
        {
            return Task.FromResult(false);
        }

        return this.TryStageCoreAsync(
            botKey,
            bindReceipt,
            appendReceipt,
            plainText,
            receiptEntryId,
            cancellationToken
        );
    }

    private async Task<bool> TryStageCoreAsync(
        string botKey,
        TelegramInboxBindReceipt bindReceipt,
        TelegramConversationAppendReceipt appendReceipt,
        string plainText,
        Guid? receiptEntryId,
        CancellationToken cancellationToken
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (
            (receiptEntryId.HasValue && receiptEntryId.Value == Guid.Empty)
            || !TelegramReplySourceValidation.IsValidStageInput(
                bindReceipt,
                appendReceipt,
                plainText
            )
        )
        {
            return false;
        }

        TelegramInboxLockedRow.EnsureCleanScope(
            this.dbContext,
            bindReceipt.Fence.InboxId,
            "stage reply"
        );
        this.EnsureOutboxMessageNotTracked(appendReceipt.MessageId, "stage reply");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "stage reply");

        using var lockedRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
            this.dbContext,
            botKey,
            bindReceipt.Fence.InboxId,
            cancellationToken
        );
        if (lockedRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var verified = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
            lockedRow.Row,
            botKey,
            bindReceipt,
            this.timeProvider,
            this.identityResolver,
            cancellationToken
        );
        if (verified is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var sourceMessage = await this.LockAndVerifySourceContextAsync(
            botKey,
            verified,
            appendReceipt,
            expectSameInbox: true,
            cancellationToken
        );
        if (sourceMessage is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var existingOutbox = await this
            .dbContext.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value"
                FROM brew.telegram_reply_outbox
                WHERE message_id = {sourceMessage.MessageId}
                LIMIT 1
                """
            )
            .ToListAsync(cancellationToken);
        if (existingOutbox.Count != 0)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        Guid? stagedReceiptJournalId = null;
        if (receiptEntryId.HasValue)
        {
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
                    WHERE j.id = {receiptEntryId.Value}
                      AND j.user_id = {verified.VerifiedOwnerUserId}
                    LIMIT 2
                    FOR UPDATE
                    """
                )
                .ToListAsync(cancellationToken);
            if (
                journalRows.Count != 1
                || !TelegramReplySourceValidation.IsMatchingLinkedReceiptForStage(
                    botKey,
                    verified,
                    receiptEntryId.Value,
                    journalRows[0]
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            var existingLinkedOutbox = await this
                .dbContext.Database.SqlQuery<Guid>(
                    $"""
                    SELECT id AS "Value"
                    FROM brew.telegram_reply_outbox
                    WHERE receipt_journal_id = {receiptEntryId.Value}
                    LIMIT 1
                    """
                )
                .ToListAsync(cancellationToken);
            if (existingLinkedOutbox.Count != 0)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }

            stagedReceiptJournalId = receiptEntryId.Value;
        }
        else
        {
            var chatKey = verified.BoundMessage.Message.PrivateChatId.ToString(
                CultureInfo.InvariantCulture
            );
            var updateId = verified.BoundMessage.UpdateId;
            var telegramMessageId = verified.BoundMessage.TelegramMessageId;
            var matchingJournals = await this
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
                    WHERE (
                        j.bot_key = {botKey}
                        AND j.chat_key = {chatKey}
                        AND j.telegram_message_id = {telegramMessageId}
                    )
                       OR (
                           j.bot_key = {botKey}
                           AND j.primary_update_id = {updateId}
                       )
                       OR EXISTS (
                           SELECT 1
                           FROM brew.inventory_receipt_journal_update AS u
                           WHERE u.bot_key = {botKey}
                             AND u.update_id = {updateId}
                             AND u.bot_key = j.bot_key
                             AND u.journal_id = j.id
                       )
                    ORDER BY j.id
                    LIMIT 2
                    FOR SHARE OF j
                    """
                )
                .ToListAsync(cancellationToken);
            if (
                matchingJournals.Count != 0
                && (
                    matchingJournals.Count != 1
                    || !TelegramReplySourceValidation.IsMatchingFailedReceiptForUnlinkedReply(
                        botKey,
                        verified,
                        matchingJournals[0]
                    )
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return false;
            }
        }

        var stillValid = await TelegramInboxBoundVerification.TryReverifyIdentityAndFenceAsync(
            lockedRow.Row,
            bindReceipt,
            verified.SenderUserId,
            verified.VerifiedOwnerUserId,
            verified.IdentityId,
            this.timeProvider,
            this.identityResolver,
            cancellationToken
        );
        if (!stillValid)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var stageNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (
            !TelegramReplyDeliveryTransitions.TryCreatePending(
                sourceMessage.MessageId,
                stageNowUtc,
                out var pendingState
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        if (
            !TelegramInboxLeaseTransitions.TryProcess(lockedRow.Row, bindReceipt.Fence, stageNowUtc)
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var outboxRow = new TelegramReplyOutboxRow
        {
            Id = Guid.NewGuid(),
            UserId = verified.VerifiedOwnerUserId,
            MessageId = sourceMessage.MessageId,
            PlainText = plainText,
            Status = nameof(TelegramReplyDeliveryStatus.Pending),
            Attempts = pendingState.Attempts,
            LeaseToken = pendingState.LeaseToken,
            LeaseUntil = pendingState.LeaseUntil,
            SentTelegramMessageId = pendingState.SentTelegramMessageId,
            CreatedAt = pendingState.CreatedAt,
            UpdatedAt = pendingState.UpdatedAt,
            ConcurrencyVersion = pendingState.Version,
            ReceiptJournalId = stagedReceiptJournalId,
        };

        try
        {
            this.dbContext.Set<TelegramReplyOutboxRow>().Add(outboxRow);
            this.dbContext.ChangeTracker.DetectChanges();
            using (this.dbContext.SuppressConcurrencyVersionAdvance())
            {
                return await transaction.TryCommitBeforeAsync(
                    verified.DeadlineUtc,
                    this.timeProvider,
                    cancellationToken
                );
            }
        }
        finally
        {
            this.DetachOutboxRow(outboxRow);
        }
    }

    public async Task<bool> TryCompleteDuplicateAsync(
        string botKey,
        TelegramInboxBindReceipt bindReceipt,
        TelegramConversationAppendReceipt appendReceipt,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramReplySourceValidation.IsValidDuplicateInput(bindReceipt, appendReceipt))
        {
            return false;
        }

        TelegramInboxLockedRow.EnsureCleanScope(
            this.dbContext,
            bindReceipt.Fence.InboxId,
            "complete duplicate"
        );

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "complete duplicate");

        using var lockedRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
            this.dbContext,
            botKey,
            bindReceipt.Fence.InboxId,
            cancellationToken
        );
        if (lockedRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var verified = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
            lockedRow.Row,
            botKey,
            bindReceipt,
            this.timeProvider,
            this.identityResolver,
            cancellationToken
        );
        if (verified is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var sourceMessage = await this.LockAndVerifySourceContextAsync(
            botKey,
            verified,
            appendReceipt,
            expectSameInbox: false,
            cancellationToken
        );
        if (sourceMessage is null || !sourceMessage.InboxId.HasValue)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        // Snapshot read only on the original inbox row so two inbox-first writers can never deadlock.
        var originalOutcomeRows = await this
            .dbContext.Database.SqlQuery<TelegramReplyOriginalOutcomeRow>(
                $"""
                SELECT
                    orig.id AS "OriginalInboxId",
                    orig.bot_key AS "OriginalBotKey",
                    orig.telegram_user_id AS "OriginalTelegramUserId",
                    orig.verified_user_id AS "OriginalVerifiedUserId",
                    orig.chat_id AS "OriginalChatId",
                    orig.status AS "OriginalStatus",
                    orig.raw_update::text AS "OriginalRawUpdateJson",
                    orig.lease_owner AS "OriginalLeaseOwner",
                    orig.lease_until AS "OriginalLeaseUntil",
                    orig.attempts AS "OriginalAttempts",
                    orig.error_code AS "OriginalErrorCode",
                    orig.concurrency_version AS "OriginalConcurrencyVersion",
                    outbox.id AS "OutboxId",
                    outbox.user_id AS "OutboxUserId",
                    outbox.message_id AS "OutboxMessageId",
                    outbox.plain_text AS "OutboxPlainText",
                    outbox.status AS "OutboxStatus",
                    outbox.attempts AS "OutboxAttempts",
                    outbox.lease_token AS "OutboxLeaseToken",
                    outbox.lease_until AS "OutboxLeaseUntil",
                    outbox.sent_telegram_message_id AS "OutboxSentTelegramMessageId",
                    outbox.created_at AS "OutboxCreatedAt",
                    outbox.updated_at AS "OutboxUpdatedAt",
                    outbox.concurrency_version AS "OutboxConcurrencyVersion"
                FROM brew.telegram_inbox AS orig
                INNER JOIN brew.telegram_reply_outbox AS outbox
                    ON outbox.message_id = {sourceMessage.MessageId}
                   AND outbox.user_id = {verified.VerifiedOwnerUserId}
                WHERE orig.id = {sourceMessage.InboxId.Value}
                  AND orig.bot_key = {botKey}
                LIMIT 2
                """
            )
            .ToListAsync(cancellationToken);

        if (
            originalOutcomeRows.Count != 1
            || !TelegramReplySourceValidation.IsValidOriginalDuplicateOutcome(
                botKey,
                verified,
                sourceMessage.InboxId.Value,
                sourceMessage.MessageId,
                originalOutcomeRows[0]
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        var stillValid = await TelegramInboxBoundVerification.TryReverifyIdentityAndFenceAsync(
            lockedRow.Row,
            bindReceipt,
            verified.SenderUserId,
            verified.VerifiedOwnerUserId,
            verified.IdentityId,
            this.timeProvider,
            this.identityResolver,
            cancellationToken
        );
        if (!stillValid)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var completeNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (
            !TelegramInboxLeaseTransitions.TryProcess(
                lockedRow.Row,
                bindReceipt.Fence,
                completeNowUtc
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return false;
        }

        this.dbContext.ChangeTracker.DetectChanges();
        using (this.dbContext.SuppressConcurrencyVersionAdvance())
        {
            return await transaction.TryCommitBeforeAsync(
                verified.DeadlineUtc,
                this.timeProvider,
                cancellationToken
            );
        }
    }

    private async Task<TelegramReplySourceMessageRow?> LockAndVerifySourceContextAsync(
        string botKey,
        VerifiedTelegramBoundInbox verified,
        TelegramConversationAppendReceipt appendReceipt,
        bool expectSameInbox,
        CancellationToken cancellationToken
    )
    {
        if (
            !await this.TryLockActiveUserIdentityAndAccessAsync(
                verified.VerifiedOwnerUserId,
                verified.IdentityId,
                verified.SenderUserId,
                cancellationToken
            )
        )
        {
            return null;
        }

        var privateChatId = verified.BoundMessage.Message.PrivateChatId;
        var conversationRows = await this
            .dbContext.Database.SqlQuery<TelegramReplyConversationLockRow>(
                $"""
                SELECT
                    c.id AS "ConversationId",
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
                WHERE c.id = {appendReceipt.ConversationId}
                  AND c.user_id = {verified.VerifiedOwnerUserId}
                  AND c.identity_id = {verified.IdentityId}
                  AND c.archived_at IS NULL
                FOR SHARE OF c
                """
            )
            .ToListAsync(cancellationToken);

        if (
            conversationRows.Count != 1
            || !TelegramReplySourceValidation.IsMatchingPrivateConversation(
                appendReceipt.ConversationId,
                conversationRows[0]
            )
        )
        {
            return null;
        }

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
                WHERE m.id = {appendReceipt.MessageId}
                  AND m.conversation_id = {appendReceipt.ConversationId}
                  AND m.user_id = {verified.VerifiedOwnerUserId}
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        if (
            messageRows.Count != 1
            || !TelegramReplySourceValidation.IsMatchingPrivateSourceMessage(
                botKey,
                verified,
                appendReceipt,
                messageRows[0],
                expectSameInbox
            )
        )
        {
            return null;
        }

        return messageRows[0];
    }

    private async Task<bool> TryLockActiveUserIdentityAndAccessAsync(
        Guid ownerUserId,
        Guid identityId,
        long senderUserId,
        CancellationToken cancellationToken
    )
    {
        var lockedUsers = await this
            .dbContext.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value"
                FROM brew.app_user
                WHERE id = {ownerUserId}
                  AND archived_at IS NULL
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);
        if (lockedUsers.Count != 1 || lockedUsers[0] != ownerUserId)
        {
            return false;
        }

        var externalUserId = senderUserId.ToString(CultureInfo.InvariantCulture);
        var lockedIdentities = await this
            .dbContext.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value"
                FROM brew.user_identity
                WHERE id = {identityId}
                  AND user_id = {ownerUserId}
                  AND provider = {TelegramIdentityReadRepository.TelegramProvider}
                  AND external_user_id = {externalUserId}
                  AND archived_at IS NULL
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);
        if (lockedIdentities.Count != 1 || lockedIdentities[0] != identityId)
        {
            return false;
        }

        var lockedAccess = await this
            .dbContext.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value"
                FROM brew.telegram_access
                WHERE telegram_user_id = {senderUserId}
                  AND allowed = TRUE
                FOR SHARE
                """
            )
            .ToListAsync(cancellationToken);

        return lockedAccess.Count == 1 && lockedAccess[0] != Guid.Empty;
    }

    private void EnsureOutboxMessageNotTracked(Guid messageId, string operationDescription)
    {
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
    }

    private void DetachOutboxRow(TelegramReplyOutboxRow outboxRow)
    {
        try
        {
            var entry = this.dbContext.Entry(outboxRow);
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
}
