using System.Diagnostics.CodeAnalysis;
using BrewBotApp.Application.Communication.Telegram;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;

namespace BrewBotApp.Infrastructure.Repositories;

internal sealed class TelegramInboxBoundReader : ITelegramInboxBoundReader
{
    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;
    private readonly ITelegramIdentityResolver identityResolver;

    public TelegramInboxBoundReader(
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

    public async Task<TelegramInboxBoundMessage?> TryReadAsync(
        string botKey,
        TelegramInboxBindReceipt receipt,
        CancellationToken cancellationToken = default
    )
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        cancellationToken.ThrowIfCancellationRequested();

        if (!TelegramInboxBoundReader.IsValidReceipt(receipt))
        {
            return null;
        }

        TelegramInboxLockedRow.EnsureCleanScope(this.dbContext, receipt.Fence.InboxId, "read");

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );
        TelegramInboxLockedRow.EnsureActiveTransaction(this.dbContext, "read");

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

        var row = lockedRow.Row;
        var lockNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (
            !string.Equals(row.BotKey, botKey, StringComparison.Ordinal)
            || !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                receipt.Fence,
                lockNowUtc,
                out _,
                out _
            )
            || !row.VerifiedUserId.HasValue
            || row.VerifiedUserId.Value != receipt.VerifiedOwnerUserId
            || !row.TelegramUserId.HasValue
            || row.TelegramUserId.Value <= 0L
            || !row.ChatId.HasValue
            || row.ChatId.Value != row.TelegramUserId.Value
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        var senderUserId = row.TelegramUserId.Value;
        var privateChatId = row.ChatId.Value;
        var verifiedOwnerUserId = row.VerifiedUserId.Value;

        var identityLink = await this.identityResolver.ResolveAsync(
            senderUserId,
            cancellationToken
        );

        var postResolveNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                receipt.Fence,
                postResolveNowUtc,
                out _,
                out _
            )
            || identityLink is null
            || identityLink.UserId != verifiedOwnerUserId
            || identityLink.IdentityId != receipt.IdentityId
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        if (
            !TelegramInboxBoundPayloadCodec.TryDecode(
                row.RawUpdate,
                out var telegramMessageId,
                out var text
            )
        )
        {
            await transaction.RollbackCleanAsync(cancellationToken);
            return null;
        }

        await transaction.RollbackCleanAsync(cancellationToken);

        var finalNowUtc = TelegramInboxLockedRow.TruncateToPostgresMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        if (
            !TelegramInboxLeaseTransitions.HasLiveMatchingFence(
                row,
                receipt.Fence,
                finalNowUtc,
                out _,
                out _
            )
        )
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        return new TelegramInboxBoundMessage(
            new TelegramSlashMessage(
                receipt.Fence.InboxId,
                senderUserId,
                privateChatId,
                verifiedOwnerUserId,
                text
            ),
            telegramMessageId
        );
    }

    private static bool IsValidReceipt([NotNullWhen(true)] TelegramInboxBindReceipt? receipt) =>
        receipt is not null
        && receipt.Fence is not null
        && receipt.Fence.InboxId != Guid.Empty
        && receipt.Fence.LeaseToken != Guid.Empty
        && receipt.Fence.ConcurrencyVersion >= 1L
        && receipt.Fence.LeaseUntil.Offset == TimeSpan.Zero
        && receipt.VerifiedOwnerUserId != Guid.Empty
        && receipt.IdentityId != Guid.Empty;
}
