using System.Globalization;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Repositories;

/// <summary>
/// Immutable private Telegram inbox claim fence required to prepare an inventory receipt journal entry.
/// </summary>
internal sealed record TelegramReceiptPreparationFence(
    string BotKey,
    TelegramInboxBindReceipt BindReceipt,
    TelegramInboxBoundMessage OriginalBoundMessage
)
{
    public bool IsUsable() =>
        !string.IsNullOrWhiteSpace(this.BotKey)
        && string.Equals(this.BotKey, this.BotKey.Trim(), StringComparison.Ordinal)
        && !this.BotKey.Contains('\0', StringComparison.Ordinal)
        && TelegramBoundTextValidation.IsUsableOrdinaryBoundMessage(
            this.OriginalBoundMessage,
            this.BindReceipt,
            this.BotKey
        )
        && this.OriginalBoundMessage.UpdateId > 0L;

    public bool MatchesRequestedIdentity(
        Guid ownerUserId,
        Guid actorId,
        InventoryReceiptIdentity identity
    ) =>
        this.IsUsable()
        && actorId != Guid.Empty
        && ownerUserId == actorId
        && ownerUserId == this.BindReceipt.VerifiedOwnerUserId
        && this.MatchesVerifiedProjection(this.OriginalBoundMessage, identity);

    public bool MatchesRechecked(
        TelegramInboxBoundMessage? rechecked,
        Guid ownerUserId,
        Guid actorId,
        InventoryReceiptIdentity identity
    ) =>
        this.IsUsable()
        && actorId != Guid.Empty
        && ownerUserId == actorId
        && ownerUserId == this.BindReceipt.VerifiedOwnerUserId
        && TelegramBoundTextValidation.MatchesOriginalOrdinaryBoundMessage(
            this.OriginalBoundMessage,
            rechecked,
            this.BindReceipt,
            this.BotKey
        )
        && this.MatchesVerifiedProjection(rechecked, identity);

    private bool MatchesVerifiedProjection(
        TelegramInboxBoundMessage bound,
        InventoryReceiptIdentity identity
    ) =>
        identity is not null
        && identity.Route is not null
        && bound.UpdateId > 0L
        && bound.TelegramMessageId > 0L
        && string.Equals(identity.Route.BotKey, this.BotKey, StringComparison.Ordinal)
        && string.Equals(
            identity.Route.ChatKey,
            bound.Message.PrivateChatId.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal
        )
        && identity.Route.ThreadKey is null
        && identity.CorrelationId == this.BindReceipt.Fence.InboxId
        && identity.CorrelationId == bound.Message.CorrelationId
        && identity.UpdateId == bound.UpdateId
        && identity.TelegramMessageId == bound.TelegramMessageId;
}
