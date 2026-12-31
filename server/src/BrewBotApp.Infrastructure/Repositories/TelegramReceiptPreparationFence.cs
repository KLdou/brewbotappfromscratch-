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

    internal InventoryReceiptIdentity ToExpectedIdentity() =>
        new(
            new InventoryReceiptRoute(
                this.BotKey,
                this.OriginalBoundMessage.Message.PrivateChatId.ToString(
                    CultureInfo.InvariantCulture
                )
            ),
            this.OriginalBoundMessage.UpdateId,
            this.OriginalBoundMessage.TelegramMessageId,
            this.BindReceipt.Fence.InboxId
        );

    public bool MatchesRequestedLookup(
        Guid ownerUserId,
        Guid actorId,
        InventoryReceiptRecoveryLookup lookup
    ) =>
        this.IsUsable()
        && lookup is not null
        && actorId != Guid.Empty
        && ownerUserId == actorId
        && ownerUserId == this.BindReceipt.VerifiedOwnerUserId
        && this.MatchesVerifiedProjectionParts(
            this.OriginalBoundMessage,
            lookup.Route,
            lookup.UpdateId,
            lookup.TelegramMessageId,
            this.BindReceipt.Fence.InboxId
        );

    public bool MatchesPrimaryIdentity(
        Guid ownerUserId,
        Guid actorId,
        Guid rowUserId,
        string rowBotKey,
        string rowChatKey,
        string? rowThreadKey,
        long rowPrimaryUpdateId,
        long rowTelegramMessageId,
        Guid rowCorrelationId
    ) =>
        this.IsUsable()
        && actorId != Guid.Empty
        && ownerUserId == actorId
        && ownerUserId == this.BindReceipt.VerifiedOwnerUserId
        && rowUserId == actorId
        && this.MatchesVerifiedProjectionParts(
            this.OriginalBoundMessage,
            new InventoryReceiptRoute(rowBotKey, rowChatKey, rowThreadKey),
            rowPrimaryUpdateId,
            rowTelegramMessageId,
            rowCorrelationId
        );

    private bool MatchesVerifiedProjection(
        TelegramInboxBoundMessage bound,
        InventoryReceiptIdentity identity
    ) =>
        identity is not null
        && this.MatchesVerifiedProjectionParts(
            bound,
            identity.Route,
            identity.UpdateId,
            identity.TelegramMessageId,
            identity.CorrelationId
        );

    private bool MatchesVerifiedProjectionParts(
        TelegramInboxBoundMessage bound,
        InventoryReceiptRoute? route,
        long updateId,
        long telegramMessageId,
        Guid correlationId
    ) =>
        route is not null
        && bound.UpdateId > 0L
        && bound.TelegramMessageId > 0L
        && string.Equals(route.BotKey, this.BotKey, StringComparison.Ordinal)
        && string.Equals(
            route.ChatKey,
            bound.Message.PrivateChatId.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal
        )
        && route.ThreadKey is null
        && correlationId == this.BindReceipt.Fence.InboxId
        && correlationId == bound.Message.CorrelationId
        && updateId == bound.UpdateId
        && telegramMessageId == bound.TelegramMessageId;
}
