using System.Globalization;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Communication.Recovery;

public delegate Task<InventoryTextTurnResult> InventoryReceiptProposal(
    InventoryVerifiedTurnEnvelope envelope,
    InventoryTurnControls controls,
    CancellationToken cancellationToken
);

public enum InventoryReceiptFlowDecisionKind
{
    Defer,
    ReadOnlyFallback,
    SafeReply,
    Confirmed,
}

public sealed record InventoryReceiptFlowDecision(
    InventoryReceiptFlowDecisionKind Kind,
    string? ReplyText = null,
    Guid? EntryId = null
);

/// <summary>
/// Runs the opt-in receipt policy for a verified private Telegram text without sending or
/// staging a reply. Only ReadOnlyFallback permits a separate ordinary read-only turn.
/// </summary>
public sealed class InventoryReceiptFlow
{
    private static readonly InventoryReceiptFlowDecision defer = new(
        InventoryReceiptFlowDecisionKind.Defer
    );

    private static readonly InventoryReceiptFlowDecision readOnlyFallback = new(
        InventoryReceiptFlowDecisionKind.ReadOnlyFallback
    );

    private static readonly InventoryReceiptFlowDecision clarification = new(
        InventoryReceiptFlowDecisionKind.SafeReply,
        "Уточните название ингредиента, количество и единицу покупки."
    );

    private static readonly InventoryReceiptFlowDecision executionFailed = new(
        InventoryReceiptFlowDecisionKind.SafeReply,
        "Покупку не удалось записать."
    );

    private readonly IApplicationActorContext actorContext;
    private readonly IInventoryReceiptExecutionCoordinator coordinator;
    private readonly ICanonicalIngredientQueries queries;
    private readonly InventoryReceiptProposal propose;

    public InventoryReceiptFlow(
        IApplicationActorContext actorContext,
        IInventoryReceiptExecutionCoordinator coordinator,
        ICanonicalIngredientQueries queries,
        InventoryReceiptProposal propose
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        this.queries = queries ?? throw new ArgumentNullException(nameof(queries));
        this.propose = propose ?? throw new ArgumentNullException(nameof(propose));
    }

    public async Task<InventoryReceiptFlowDecision> ProcessAsync(
        InventoryVerifiedTurnEnvelope envelope,
        InventoryReceiptIdentity identity,
        InventoryTurnControls controls,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (
            envelope is null
            || identity is null
            || controls is null
            || !IsEligible(envelope, identity, controls)
            || !this.IsCurrentActor(envelope.ResolvedUserId)
        )
        {
            return InventoryReceiptFlow.defer;
        }

        var ownerId = envelope.ResolvedUserId;
        var actor = new InventoryReceiptActor(ownerId, IsAllowed: true, IsActive: true);
        var lookup = new InventoryReceiptRecoveryLookup(
            identity.Route,
            identity.UpdateId,
            identity.TelegramMessageId
        );
        var recovered = await this.coordinator.RecoverForOutboxAsync(
            new InventoryReceiptRecoveryRequest(actor, lookup),
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();
        if (!this.IsCurrentActor(ownerId))
        {
            return InventoryReceiptFlow.defer;
        }

        if (!IsCleanMiss(recovered))
        {
            return DecideFromRecovery(identity.CorrelationId, envelope.Text, recovered);
        }

        var known = await InventoryReceiptIntent.ResolveAsync(
            envelope.Text,
            this.queries,
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();
        if (!this.IsCurrentActor(ownerId))
        {
            return InventoryReceiptFlow.defer;
        }

        if (known is null)
        {
            return InventoryReceiptFlow.readOnlyFallback;
        }

        var trustedContext = new InventoryTrustedTurnContext(
            ownerId,
            envelope.ConversationScope,
            new KnownIngredientTurnSelection(known)
        );
        var idempotencyKey = $"telegram-receipt:{identity.CorrelationId:N}";
        var proposed = await this.propose(
            envelope with
            {
                TrustedContext = trustedContext,
            },
            controls with
            {
                MutationIdempotencyKey = idempotencyKey,
            },
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();
        if (
            !this.IsCurrentActor(ownerId)
            || proposed is null
            || proposed.CorrelationId != identity.CorrelationId
            || proposed.Outcome
                is InventoryTurnOutcome.AuthenticationRequired
                    or InventoryTurnOutcome.PermissionDenied
        )
        {
            return InventoryReceiptFlow.defer;
        }

        if (
            proposed.Outcome != InventoryTurnOutcome.ReceiptProposed
            || proposed.ReplyText is not null
            || proposed.CommittedReceipt is not null
            || proposed.QueryError is not null
            || proposed.CommandError is not null
            || proposed.BindingErrorCode is not null
            || proposed.ClarificationReason is not null
            || proposed.ContextClarificationReason is not null
            || proposed.ProposedReceipt is not { } proposal
            || !InventoryReceiptIntent.Matches(envelope.Text, known, proposal)
        )
        {
            return InventoryReceiptFlow.clarification;
        }

        var trustedArguments = proposal with
        {
            OriginalName = known.Name,
            IngredientKind = known.IngredientKind,
        };
        var execution = await this.coordinator.ExecuteForOutboxAsync(
            new InventoryReceiptPrepareRequest(actor, identity, trustedArguments, idempotencyKey),
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();
        if (!this.IsCurrentActor(ownerId))
        {
            return InventoryReceiptFlow.defer;
        }

        return DecideFromRecovery(identity.CorrelationId, envelope.Text, execution);
    }

    private bool IsCurrentActor(Guid ownerId) =>
        this.actorContext.UserId == ownerId && this.actorContext.CanMutateDomain;

    private static bool IsEligible(
        InventoryVerifiedTurnEnvelope envelope,
        InventoryReceiptIdentity identity,
        InventoryTurnControls controls
    ) =>
        envelope.ResolvedUserId != Guid.Empty
        && envelope.IsIdentityAllowed
        && envelope.IsIdentityActive
        && envelope.UpdateKind == InventoryTurnUpdateKind.TextMessage
        && !string.IsNullOrWhiteSpace(envelope.Text)
        && !envelope.Text.TrimStart().StartsWith('/')
        && envelope.TrustedContext is null
        && envelope.ConversationScope is { } scope
        && identity.CorrelationId != Guid.Empty
        && identity.CorrelationId == envelope.CorrelationId
        && identity.UpdateId > 0
        && identity.TelegramMessageId > 0
        && IsPrivateMainRoute(identity.Route, scope)
        && controls.InventoryGroupEnabled
        && controls.CanonicalGroupEnabled
        && controls.WritesEnabled
        && controls.MutationIdempotencyKey is null
        && controls.MaxModelSteps > 0
        && controls.MaxToolCalls > 0
        && controls.TotalTokenBudget > 0;

    private static bool IsPrivateMainRoute(
        InventoryReceiptRoute? route,
        InventoryTurnConversationScope scope
    ) =>
        route is not null
        && route.ThreadKey is null
        && !string.IsNullOrWhiteSpace(route.BotKey)
        && !route.BotKey.Contains('\0')
        && route.BotKey.Length == route.BotKey.Trim().Length
        && route.BotKey == scope.BotKey
        && route.ChatKey == scope.ChatKey
        && scope.ChannelOrThreadKey == "main"
        && long.TryParse(
            route.ChatKey,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var chatId
        )
        && chatId > 0
        && route.ChatKey == chatId.ToString(CultureInfo.InvariantCulture);

    private static bool IsCleanMiss(InventoryReceiptRecoveryResult? result) =>
        result
            is {
                Outcome: InventoryReceiptRecoveryOutcome.NotFound,
                EntryId: null,
                CorrelationId: null,
                Receipt: null,
                CommandError: null,
                PreparedArguments: null,
                ExecutedInThisCall: false,
                DeliveredInThisCall: false,
                DeliveryAlreadyCompleted: false,
            };

    private static InventoryReceiptFlowDecision DecideFromRecovery(
        Guid inboxId,
        string? originalText,
        InventoryReceiptRecoveryResult? result
    )
    {
        if (
            result is null
            || result.CorrelationId != inboxId
            || result.EntryId is not { } entryId
            || entryId == Guid.Empty
        )
        {
            return InventoryReceiptFlow.defer;
        }

        if (InventoryReceiptConfirmation.TryFormat(inboxId, originalText, result) is { } reply)
        {
            return new InventoryReceiptFlowDecision(
                InventoryReceiptFlowDecisionKind.Confirmed,
                reply,
                entryId
            );
        }

        if (
            result is
            {
                Outcome: InventoryReceiptRecoveryOutcome.ExecutionFailed,
                Receipt: null,
                CommandError: not null,
                DeliveredInThisCall: false,
                DeliveryAlreadyCompleted: false,
            }
        )
        {
            return InventoryReceiptFlow.executionFailed;
        }

        return InventoryReceiptFlow.defer;
    }
}
