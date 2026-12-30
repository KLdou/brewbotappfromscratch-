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

    public async Task<TelegramConversationAppendReceipt?> TryAppendAsync(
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

        var insertAtUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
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

        var message = verified.BoundMessage.Message;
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
                WHERE c.id = {conversationId}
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
                conversationId,
                TelegramConversationAppendDisposition.Inserted
            );
        }

        if (affected != 0)
        {
            throw new InvalidOperationException(
                $"Unexpected row count ({affected}) returned when inserting a Telegram conversation message."
            );
        }

        var candidates = await this.LoadCandidatesAsync(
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
            candidates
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

        var matched = candidates[0];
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
}
