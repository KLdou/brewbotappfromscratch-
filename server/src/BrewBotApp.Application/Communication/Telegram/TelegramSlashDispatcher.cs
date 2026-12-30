using System.Globalization;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.BrewDay;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Communication.Telegram;

/// <summary>
/// Internal read-only dispatcher that authorizes a claimed private Telegram text message
/// against fresh sender resolution and scoped actor identity before routing slash reads.
/// </summary>
public interface ITelegramSlashDispatcher
{
    Task<BrewDaySlashRouteResult?> DispatchAsync(
        TelegramSlashMessage message,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    );
}

public sealed class TelegramSlashDispatcher : ITelegramSlashDispatcher
{
    private const string privateMainChannelKey = "main";

    private readonly ITelegramIdentityResolver identityResolver;
    private readonly IApplicationActorContext actorContext;
    private readonly IBrewDaySlashRouter slashRouter;

    public TelegramSlashDispatcher(
        ITelegramIdentityResolver identityResolver,
        IApplicationActorContext actorContext,
        IBrewDaySlashRouter slashRouter
    )
    {
        this.identityResolver =
            identityResolver ?? throw new ArgumentNullException(nameof(identityResolver));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.slashRouter = slashRouter ?? throw new ArgumentNullException(nameof(slashRouter));
    }

    public async Task<BrewDaySlashRouteResult?> DispatchAsync(
        TelegramSlashMessage message,
        BrewDayReadTarget? target,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (
            message is null
            || message.CorrelationId == Guid.Empty
            || message.VerifiedOwnerUserId == Guid.Empty
            || message.SenderTelegramUserId <= 0
            || message.PrivateChatId != message.SenderTelegramUserId
            || string.IsNullOrWhiteSpace(message.Text)
            || (message.VerifiedBotKey is not null && !IsValidBotKey(message.VerifiedBotKey))
        )
        {
            return null;
        }

        if (
            this.actorContext.UserId == Guid.Empty
            || this.actorContext.UserId != message.VerifiedOwnerUserId
        )
        {
            return null;
        }

        var initialLink = await this.identityResolver.ResolveAsync(
            message.SenderTelegramUserId,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        if (
            initialLink is null
            || initialLink.IdentityId == Guid.Empty
            || initialLink.UserId == Guid.Empty
            || initialLink.UserId != message.VerifiedOwnerUserId
            || this.actorContext.UserId != message.VerifiedOwnerUserId
        )
        {
            return null;
        }

        var conversationScope = message.VerifiedBotKey is null
            ? null
            : new InventoryTurnConversationScope(
                BotKey: message.VerifiedBotKey,
                ChatKey: message.PrivateChatId.ToString(CultureInfo.InvariantCulture),
                ChannelOrThreadKey: privateMainChannelKey
            );

        var envelope = new InventoryVerifiedTurnEnvelope(
            CorrelationId: message.CorrelationId,
            ResolvedUserId: initialLink.UserId,
            IsIdentityAllowed: true,
            IsIdentityActive: true,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: message.Text,
            ConversationScope: conversationScope,
            TrustedContext: null
        );

        var routeResult = await this.slashRouter.RouteAsync(
            envelope,
            target,
            inventoryGroupEnabled,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        var recheckedLink = await this.identityResolver.ResolveAsync(
            message.SenderTelegramUserId,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();

        if (
            routeResult is null
            || recheckedLink is null
            || recheckedLink.IdentityId == Guid.Empty
            || recheckedLink.UserId == Guid.Empty
            || recheckedLink != initialLink
            || this.actorContext.UserId != message.VerifiedOwnerUserId
            || routeResult.CorrelationId != message.CorrelationId
        )
        {
            return null;
        }

        return routeResult;
    }

    private static bool IsValidBotKey(string botKey) =>
        !string.IsNullOrWhiteSpace(botKey)
        && string.Equals(botKey, botKey.Trim(), StringComparison.Ordinal)
        && !botKey.Contains('\0', StringComparison.Ordinal);
}
