using System.Globalization;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Processes a stored ordinary verified private Telegram text row through claim, bind, append, metered read-only execution, and durable reply staging.
/// </summary>
internal sealed class TelegramPrivateOrdinaryTextProcessor
{
    private const string privateMainChannelKey = "main";

    private readonly IServiceScopeFactory scopeFactory;
    private readonly TelegramOrdinaryTextBudgets budgets;

    public TelegramPrivateOrdinaryTextProcessor(
        IServiceScopeFactory scopeFactory,
        TelegramOrdinaryTextBudgets budgets
    )
    {
        this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        this.budgets = budgets ?? throw new ArgumentNullException(nameof(budgets));
    }

    /// <summary>
    /// Processes a stored ordinary private Telegram text row and atomically stages its safe reply or completes a duplicate update.
    /// Returns <see langword="true"/> only when the staging store confirms the transaction committed; it never sends a message.
    /// </summary>
    public async Task<bool> TryProcessAndStageAsync(
        string botKey,
        Guid inboxId,
        TimeSpan leaseDuration,
        bool inventoryGroupEnabled,
        CancellationToken cancellationToken = default
    )
    {
        var prepared = await TelegramPrivateTextPreparation.TryClaimBindAndAppendAsync(
            this.scopeFactory,
            botKey,
            inboxId,
            leaseDuration,
            cancellationToken
        );
        if (prepared is null)
        {
            return false;
        }

        if (
            prepared.AppendReceipt.Disposition
            == TelegramConversationAppendDisposition.DuplicateUpdate
        )
        {
            await using var duplicateScope = this.scopeFactory.CreateAsyncScope();
            var duplicateStore =
                duplicateScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
            return await duplicateStore.TryCompleteDuplicateAsync(
                botKey,
                prepared.BindReceipt,
                prepared.AppendReceipt,
                cancellationToken
            );
        }

        if (!TelegramPrivateTextPreparation.CanDispatchAfterAppend(prepared.AppendReceipt))
        {
            return false;
        }

        TelegramInboxBoundMessage? initialBound;
        await using (var initialScope = this.scopeFactory.CreateAsyncScope())
        {
            var boundReader =
                initialScope.ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>();
            initialBound = await boundReader.TryReadAsync(
                botKey,
                prepared.BindReceipt,
                cancellationToken
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (
            !TelegramBoundTextValidation.IsUsableOrdinaryBoundMessage(
                initialBound,
                prepared.BindReceipt,
                botKey
            )
        )
        {
            return false;
        }

        InventoryTextTurnResult? turnResult;
        bool actorRemainedReadOnlyForOwner;
        await using (var executionScope = this.scopeFactory.CreateAsyncScope())
        {
            var actorContext =
                executionScope.ServiceProvider.GetRequiredService<TelegramSlashReadActorContext>();
            actorContext.Initialize(initialBound.Message.VerifiedOwnerUserId);

            var toolBinder =
                executionScope.ServiceProvider.GetRequiredService<IInventoryToolBinder>();
            var toolAdapter =
                executionScope.ServiceProvider.GetRequiredService<IInventoryToolAdapter>();
            var canonicalIngredientQueries =
                executionScope.ServiceProvider.GetRequiredService<ICanonicalIngredientQueries>();
            var model =
                executionScope.ServiceProvider.GetRequiredService<IInventoryTextTurnModel>();
            var domainDiscoveryModel =
                executionScope.ServiceProvider.GetRequiredService<IInventoryDomainDiscoveryModel>();

            var tokenMeter = new TelegramInventoryTokenMeter(
                this.scopeFactory,
                this.budgets.DailyTokenLimit
            );
            var turnHandler = new InventoryTextTurnHandler(
                actorContext,
                toolBinder,
                toolAdapter,
                canonicalIngredientQueries,
                model,
                domainDiscoveryModel,
                tokenMeter
            );

            var conversationScope = new InventoryTurnConversationScope(
                BotKey: botKey,
                ChatKey: initialBound.Message.PrivateChatId.ToString(CultureInfo.InvariantCulture),
                ChannelOrThreadKey: privateMainChannelKey
            );
            var envelope = new InventoryVerifiedTurnEnvelope(
                CorrelationId: initialBound.Message.CorrelationId,
                ResolvedUserId: initialBound.Message.VerifiedOwnerUserId,
                IsIdentityAllowed: true,
                IsIdentityActive: true,
                UpdateKind: InventoryTurnUpdateKind.TextMessage,
                Text: initialBound.Message.Text,
                ConversationScope: conversationScope,
                TrustedContext: null
            );
            var controls = new InventoryTurnControls(
                InventoryGroupEnabled: inventoryGroupEnabled,
                WritesEnabled: false,
                MutationIdempotencyKey: null,
                MaxModelSteps: this.budgets.MaxModelSteps,
                MaxToolCalls: this.budgets.MaxToolCalls,
                TotalTokenBudget: this.budgets.TurnTokenBudget,
                CanonicalGroupEnabled: inventoryGroupEnabled
            );

            turnResult = await turnHandler.HandleAsync(envelope, controls, cancellationToken);
            actorRemainedReadOnlyForOwner =
                actorContext.UserId == initialBound.Message.VerifiedOwnerUserId
                && !actorContext.CanMutateDomain;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!actorRemainedReadOnlyForOwner)
        {
            return false;
        }

        var plainText = TelegramOrdinaryTextReplyFormatter.TryFormat(
            initialBound.Message.CorrelationId,
            turnResult
        );
        if (plainText is null)
        {
            return false;
        }

        TelegramInboxBoundMessage? recheckedBound;
        await using (var recheckScope = this.scopeFactory.CreateAsyncScope())
        {
            var boundReader =
                recheckScope.ServiceProvider.GetRequiredService<ITelegramInboxBoundReader>();
            recheckedBound = await boundReader.TryReadAsync(
                botKey,
                prepared.BindReceipt,
                cancellationToken
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (
            !TelegramBoundTextValidation.MatchesOriginalOrdinaryBoundMessage(
                initialBound,
                recheckedBound,
                prepared.BindReceipt,
                botKey
            )
            || turnResult!.CorrelationId != recheckedBound.Message.CorrelationId
        )
        {
            return false;
        }

        await using var stageScope = this.scopeFactory.CreateAsyncScope();
        var stagingStore =
            stageScope.ServiceProvider.GetRequiredService<ITelegramSlashReplyStagingStore>();
        return await stagingStore.TryStageAsync(
            botKey,
            prepared.BindReceipt,
            prepared.AppendReceipt,
            plainText,
            cancellationToken
        );
    }
}
