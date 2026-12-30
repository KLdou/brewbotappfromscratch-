using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramConversationAppendRepository : ITelegramConversationAppendRepository
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramIdentityResolver identityResolver;

    public TelegramConversationAppendRepository(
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

    public Task<TelegramConversationAppendReceipt?> TryAppendAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        Guid conversationId,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        if (conversationId == Guid.Empty)
        {
            throw new ArgumentException(
                "ConversationId must not be empty.",
                nameof(conversationId)
            );
        }

        return this.TryAppendCoreAsync(botKey, receipt, conversationId, cancellationToken);
    }

    public Task<TelegramConversationAppendReceipt?> TryAppendPrivateAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        return this.TryAppendCoreAsync(
            botKey,
            receipt,
            explicitConversationId: null,
            cancellationToken
        );
    }

    private async Task<TelegramConversationAppendReceipt?> TryAppendCoreAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        Guid? explicitConversationId,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramInboxBoundVerification.IsValidReceipt(receipt))
        {
            return null;
        }

        TelegramInboxLockedRow.EnsureCleanScope(this.dbContext, receipt.Fence.InboxId, "append");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "append");

        using var lockedRow = await TelegramInboxLockedRow.LoadForUpdateAsync(
            this.dbContext,
            botKey,
            receipt.Fence.InboxId,
            cancellationToken
        );
        if (lockedRow is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var verified = await TelegramInboxBoundVerification.TryVerifyLockedAsync(
            lockedRow.Row,
            botKey,
            receipt,
            this.timeProvider,
            this.identityResolver,
            cancellationToken
        );
        if (verified is null)
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var message = verified.BoundMessage.Message;
        Guid targetConversationId;
        DateTimeOffset insertAtUtc;

        if (explicitConversationId.HasValue)
        {
            insertAtUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
                this.timeProvider.GetUtcNow()
            );
            if (
                !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                    lockedRow.Row,
                    receipt.Fence,
                    insertAtUtc,
                    out _,
                    out _
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            targetConversationId = explicitConversationId.Value;
        }
        else
        {
            var identityLocked = await this.TryLockActiveUserIdentityAsync(
                verified.IdentityId,
                verified.VerifiedOwnerUserId,
                cancellationToken
            );
            if (!identityLocked)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            var candidates = await this.SelectPrivateConversationCandidatesAsync(
                verified.VerifiedOwnerUserId,
                verified.IdentityId,
                botKey,
                message.PrivateChatId,
                cancellationToken
            );
            var selectionOutcome = TelegramConversationPrivateSelection.Classify(
                candidates,
                out var selectedConversationId
            );
            if (selectionOutcome == TelegramConversationPrivateSelectionOutcome.Reject)
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            insertAtUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
                this.timeProvider.GetUtcNow()
            );
            if (
                !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                    lockedRow.Row,
                    receipt.Fence,
                    insertAtUtc,
                    out _,
                    out _
                )
            )
            {
                await transaction.RollbackCleanAsync(cancellationToken);
                return null;
            }

            if (selectionOutcome == TelegramConversationPrivateSelectionOutcome.CreateNew)
            {
                targetConversationId = await this.InsertMinimalConversationAsync(
                    verified.VerifiedOwnerUserId,
                    verified.IdentityId,
                    insertAtUtc,
                    cancellationToken
                );
            }
            else
            {
                targetConversationId = selectedConversationId!.Value;
            }
        }

        var newMessageId = Guid.NewGuid();
        var affected = await this.dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO brew.conversation_message (
                id,
                user_id,
                conversation_id,
                inbox_id,
                role,
                kind,
                text,
                bot_key,
                chat_id,
                telegram_message_id,
                created_at
            )
            SELECT
                {newMessageId},
                locked.user_id,
                locked.id,
                {receipt.Fence.InboxId},
                'User',
                'Text',
                {message.Text},
                {botKey},
                {message.PrivateChatId},
                {verified.BoundMessage.TelegramMessageId},
                {insertAtUtc}
            FROM (
                SELECT c.id, c.user_id
                FROM brew.conversation AS c
                WHERE c.id = {targetConversationId}
                  AND c.user_id = {verified.VerifiedOwnerUserId}
                  AND c.identity_id = {verified.IdentityId}
                  AND c.archived_at IS NULL
                FOR SHARE
            ) AS locked
            ON CONFLICT DO NOTHING
            """,
            cancellationToken
        );

        if (affected == 1)
        {
            var stillValid = await TelegramInboxBoundVerification.TryReverifyIdentityAndFenceAsync(
                lockedRow.Row,
                receipt,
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
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (
                !await transaction.TryCommitBeforeAsync(
                    verified.DeadlineUtc,
                    this.timeProvider,
                    cancellationToken
                )
            )
            {
                return null;
            }

            return new TelegramConversationAppendReceipt(
                newMessageId,
                targetConversationId,
                TelegramConversationAppendDisposition.Inserted
            );
        }

        if (affected != 0)
        {
            throw new InvalidOperationException(
                $"Unexpected row count ({affected}) returned when inserting a Telegram conversation message."
            );
        }

        var matchCandidates = await this.LoadCandidatesAsync(
            botKey,
            receipt.Fence.InboxId,
            message.PrivateChatId,
            verified.BoundMessage.TelegramMessageId,
            cancellationToken
        );
        var outcome = TelegramConversationMatchClassifier.Classify(
            botKey,
            receipt,
            verified.BoundMessage,
            matchCandidates
        );
        if (
            outcome != TelegramConversationMatchOutcome.SameInbox
            && outcome != TelegramConversationMatchOutcome.DuplicateUpdate
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var replayStillValid =
            await TelegramInboxBoundVerification.TryReverifyIdentityAndFenceAsync(
                lockedRow.Row,
                receipt,
                verified.SenderUserId,
                verified.VerifiedOwnerUserId,
                verified.IdentityId,
                this.timeProvider,
                this.identityResolver,
                cancellationToken
            );
        await transaction.RollbackCleanAsync(cancellationToken);
        if (
            !replayStillValid
            || !TelegramInboxBoundVerification.IsFenceLive(
                lockedRow.Row,
                receipt.Fence,
                this.timeProvider
            )
        )
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var matched = matchCandidates[0];
        var disposition =
            outcome == TelegramConversationMatchOutcome.SameInbox
                ? TelegramConversationAppendDisposition.SameInbox
                : TelegramConversationAppendDisposition.DuplicateUpdate;
        return new TelegramConversationAppendReceipt(
            matched.MessageId,
            matched.ConversationId,
            disposition
        );
    }

    private async Task<bool> TryLockActiveUserIdentityAsync(
        Guid identityId,
        Guid ownerUserId,
        CancellationToken cancellationToken
    )
    {
        var lockedIds = await this
            .dbContext.Database.SqlQuery<Guid>(
                $"""
                SELECT id AS "Value"
                FROM brew.user_identity
                WHERE id = {identityId}
                  AND user_id = {ownerUserId}
                  AND archived_at IS NULL
                FOR NO KEY UPDATE
                """
            )
            .ToListAsync(cancellationToken);

        return lockedIds.Count == 1 && lockedIds[0] == identityId;
    }

    private async Task<
        List<TelegramConversationPrivateCandidate>
    > SelectPrivateConversationCandidatesAsync(
        Guid ownerUserId,
        Guid identityId,
        string botKey,
        long privateChatId,
        CancellationToken cancellationToken
    )
    {
        var rows = await this
            .dbContext.Database.SqlQuery<PrivateConversationSelectionRow>(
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
                WHERE c.user_id = {ownerUserId}
                  AND c.identity_id = {identityId}
                  AND c.archived_at IS NULL
                  AND EXISTS (
                      SELECT 1
                      FROM brew.conversation_message AS match_msg
                      WHERE match_msg.user_id = c.user_id
                        AND match_msg.conversation_id = c.id
                        AND match_msg.role = 'User'
                        AND match_msg.bot_key = {botKey}
                        AND match_msg.chat_id = {privateChatId}
                  )
                ORDER BY c.id
                LIMIT 2
                """
            )
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(row => new TelegramConversationPrivateCandidate(
            row.ConversationId,
            row.HasOtherUserHistory
        ));
    }

    private async Task<Guid> InsertMinimalConversationAsync(
        Guid ownerUserId,
        Guid identityId,
        DateTimeOffset createdAtUtc,
        CancellationToken cancellationToken
    )
    {
        var conversationId = Guid.NewGuid();
        var created = await this.dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO brew.conversation (
                id,
                user_id,
                identity_id,
                title,
                active_plan_id,
                active_session_id,
                summary,
                summary_as_of,
                created_at,
                updated_at,
                concurrency_version,
                archived_at
            )
            VALUES (
                {conversationId},
                {ownerUserId},
                {identityId},
                NULL,
                NULL,
                NULL,
                NULL,
                NULL,
                {createdAtUtc},
                {createdAtUtc},
                1,
                NULL
            )
            """,
            cancellationToken
        );
        if (created != 1)
        {
            throw new InvalidOperationException(
                $"Unexpected row count ({created}) returned when creating a Telegram conversation."
            );
        }

        return conversationId;
    }

    private Task<List<TelegramConversationMatchCandidate>> LoadCandidatesAsync(
        string botKey,
        Guid inboxId,
        long privateChatId,
        long telegramMessageId,
        CancellationToken cancellationToken
    ) =>
        (
            from message in this.dbContext.Set<ConversationMessageRow>().AsNoTracking()
            join conversation in this.dbContext.Set<ConversationRow>().AsNoTracking()
                on new { message.UserId, message.ConversationId } equals new
                {
                    conversation.UserId,
                    ConversationId = conversation.Id,
                }
            where
                message.InboxId == inboxId
                || (
                    message.Role == "User"
                    && message.BotKey == botKey
                    && message.ChatId == privateChatId
                    && message.TelegramMessageId == telegramMessageId
                )
            select new TelegramConversationMatchCandidate(
                message.Id,
                message.ConversationId,
                conversation.IdentityId,
                message.UserId,
                message.InboxId,
                message.Role,
                message.Kind,
                message.BotKey,
                message.ChatId,
                message.TelegramMessageId,
                message.Text
            )
        ).ToListAsync(cancellationToken);

    private sealed class PrivateConversationSelectionRow
    {
        public Guid ConversationId { get; init; }
        public bool HasOtherUserHistory { get; init; }
    }
}
