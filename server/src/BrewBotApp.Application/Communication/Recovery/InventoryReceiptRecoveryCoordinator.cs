using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Communication.Recovery;

public sealed class InventoryReceiptRecoveryCoordinator : IInventoryReceiptRecoveryCoordinator
{
    private const int maxIdempotencyKeyUtf8Bytes = 256;
    private const string defaultDeliveryFailureCode = "delivery_failed";
    private const string deliveryExceptionFailureCode = "delivery_exception";

    private readonly IApplicationActorContext actorContext;
    private readonly IInventoryReceiptRecoveryStore store;
    private readonly IInventoryToolAdapter toolAdapter;
    private readonly IInventoryReceiptDeliveryPort deliveryPort;

    public InventoryReceiptRecoveryCoordinator(
        IApplicationActorContext actorContext,
        IInventoryReceiptRecoveryStore store,
        IInventoryToolAdapter toolAdapter,
        IInventoryReceiptDeliveryPort deliveryPort
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.toolAdapter = toolAdapter ?? throw new ArgumentNullException(nameof(toolAdapter));
        this.deliveryPort = deliveryPort ?? throw new ArgumentNullException(nameof(deliveryPort));
    }

    public async Task<InventoryReceiptRecoveryResult> ExecutePreparedAsync(
        InventoryReceiptPrepareRequest request,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);

        var authFailure = this.ValidateActorAccess(request.Actor);
        if (authFailure is not null)
        {
            return authFailure;
        }

        if (
            request.Identity is null
            || !IsCanonicalRoute(request.Identity.Route)
            || request.Identity.UpdateId <= 0
            || request.Identity.TelegramMessageId <= 0
            || request.Identity.CorrelationId == Guid.Empty
            || request.Arguments is null
            || !IsValidIdempotencyKey(request.IdempotencyKey)
        )
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.InvalidRequest
            );
        }

        var canonicalRoute = request.Identity.Route;
        var normalizedKey = request.IdempotencyKey.Trim();

        var prepareResult = await this.store.PrepareOrGetAsync(
            this.actorContext.UserId,
            request.Identity,
            request.Arguments,
            normalizedKey,
            cancellationToken
        );

        switch (prepareResult.Status)
        {
            case ReceiptJournalPrepareStatus.Conflict:
                return new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.Conflict);

            case ReceiptJournalPrepareStatus.AccessMismatch:
                return new InventoryReceiptRecoveryResult(
                    InventoryReceiptRecoveryOutcome.PermissionDenied
                );

            case ReceiptJournalPrepareStatus.Created:
            case ReceiptJournalPrepareStatus.Existing:
                if (prepareResult.Entry is null)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.InvalidRequest
                    );
                }

                if (!this.IsAuthorizedForEntry(request.Actor, canonicalRoute, prepareResult.Entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.PermissionDenied
                    );
                }

                return await this.ContinueEntryAsync(
                    prepareResult.Entry,
                    request.Actor,
                    canonicalRoute,
                    allowExecutionRecovery: false,
                    cancellationToken
                );

            default:
                return new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.Conflict);
        }
    }

    public async Task<InventoryReceiptRecoveryResult> RecoverAsync(
        InventoryReceiptRecoveryRequest request,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);

        var authFailure = this.ValidateActorAccess(request.Actor);
        if (authFailure is not null)
        {
            return authFailure;
        }

        if (
            request.Lookup is null
            || !IsCanonicalRoute(request.Lookup.Route)
            || request.Lookup.UpdateId <= 0
            || request.Lookup.TelegramMessageId <= 0
        )
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.InvalidRequest
            );
        }

        var canonicalRoute = request.Lookup.Route;
        var lookupResult = await this.store.TryGetByIdentityAsync(
            this.actorContext.UserId,
            request.Lookup,
            cancellationToken
        );

        switch (lookupResult.Status)
        {
            case ReceiptJournalLookupStatus.NotFound:
                return new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.NotFound);

            case ReceiptJournalLookupStatus.Conflict:
                return new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.Conflict);

            case ReceiptJournalLookupStatus.AccessMismatch:
                return new InventoryReceiptRecoveryResult(
                    InventoryReceiptRecoveryOutcome.PermissionDenied
                );

            case ReceiptJournalLookupStatus.Found:
                if (lookupResult.Entry is null)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.NotFound
                    );
                }

                if (!this.IsAuthorizedForEntry(request.Actor, canonicalRoute, lookupResult.Entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.PermissionDenied
                    );
                }

                return await this.ContinueEntryAsync(
                    lookupResult.Entry,
                    request.Actor,
                    canonicalRoute,
                    allowExecutionRecovery: true,
                    cancellationToken
                );

            default:
                return new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.Conflict);
        }
    }

    private async Task<InventoryReceiptRecoveryResult> ContinueEntryAsync(
        PreparedInventoryReceiptRecord entry,
        InventoryReceiptActor actor,
        InventoryReceiptRoute currentRoute,
        bool allowExecutionRecovery,
        CancellationToken cancellationToken
    )
    {
        var executedInThisCall = false;

        if (entry.ExecutionState == InventoryReceiptExecutionState.Failed)
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.ExecutionFailed,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId,
                CommandError: entry.CommandError
            );
        }

        if (entry.ExecutionState != InventoryReceiptExecutionState.Succeeded)
        {
            var claimMode = allowExecutionRecovery
                ? ReceiptExecutionClaimMode.AllowRecovery
                : ReceiptExecutionClaimMode.InitialOnly;
            var claim = await this.store.TryClaimExecutionAsync(
                entry.EntryId,
                claimMode,
                cancellationToken
            );
            switch (claim.Status)
            {
                case ReceiptClaimStatus.Busy:
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.Busy,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );

                case ReceiptClaimStatus.RecoveryRequired:
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );

                case ReceiptClaimStatus.NotFound:
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.NotFound,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );

                case ReceiptClaimStatus.NotEligible:
                    if (claim.Entry is null || claim.Entry.EntryId != entry.EntryId)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId
                        );
                    }

                    entry = claim.Entry;
                    if (!this.IsAuthorizedForEntry(actor, currentRoute, entry))
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.PermissionDenied
                        );
                    }

                    if (entry.ExecutionState == InventoryReceiptExecutionState.Failed)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ExecutionFailed,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId,
                            CommandError: entry.CommandError
                        );
                    }

                    if (entry.ExecutionState == InventoryReceiptExecutionState.CommitOutcomeUnknown)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId
                        );
                    }

                    if (entry.ExecutionState != InventoryReceiptExecutionState.Succeeded)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.Busy,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId
                        );
                    }

                    break;

                case ReceiptClaimStatus.Claimed:
                    if (
                        claim.FencingToken <= 0
                        || claim.Entry is null
                        || claim.Entry.EntryId != entry.EntryId
                    )
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId
                        );
                    }

                    var executionToken = claim.FencingToken;
                    entry = claim.Entry;

                    cancellationToken.ThrowIfCancellationRequested();
                    if (!this.IsAuthorizedForEntry(actor, currentRoute, entry))
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.PermissionDenied
                        );
                    }

                    CommandResult<RecordInventoryReceiptResult> commandResult;
                    try
                    {
                        commandResult = await this.toolAdapter.RecordReceiptAsync(
                            entry.Arguments,
                            entry.IdempotencyKey,
                            cancellationToken
                        );
                    }
                    catch (OperationCanceledException)
                        when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (CommitOutcomeUnknownException)
                    {
                        return await this.PersistCommitOutcomeUnknownAsync(
                            entry,
                            executionToken,
                            cancellationToken
                        );
                    }
                    catch (Exception)
                    {
                        return await this.PersistCommitOutcomeUnknownAsync(
                            entry,
                            executionToken,
                            cancellationToken
                        );
                    }

                    if (commandResult.IsSuccess && commandResult.Value is not null)
                    {
                        ReceiptMutationResult saveSuccess;
                        try
                        {
                            saveSuccess = await this.store.SaveExecutionSuccessAsync(
                                entry.EntryId,
                                executionToken,
                                commandResult.Value,
                                cancellationToken
                            );
                        }
                        catch (OperationCanceledException)
                            when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception)
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                                EntryId: entry.EntryId,
                                CorrelationId: entry.CorrelationId
                            );
                        }

                        if (saveSuccess.Status == ReceiptMutationStatus.StaleFencingToken)
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.StaleClaim,
                                EntryId: entry.EntryId,
                                CorrelationId: entry.CorrelationId
                            );
                        }

                        if (
                            saveSuccess.Status != ReceiptMutationStatus.Updated
                            || saveSuccess.Entry is null
                            || saveSuccess.Entry.EntryId != entry.EntryId
                        )
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                                EntryId: entry.EntryId,
                                CorrelationId: entry.CorrelationId
                            );
                        }

                        entry = saveSuccess.Entry;
                        executedInThisCall = true;
                    }
                    else
                    {
                        var error =
                            commandResult.Error ?? new CommandError(CommandFailureKind.InvalidData);
                        ReceiptMutationResult saveFailure;
                        try
                        {
                            saveFailure = await this.store.SaveExecutionFailureAsync(
                                entry.EntryId,
                                executionToken,
                                error,
                                cancellationToken
                            );
                        }
                        catch (OperationCanceledException)
                            when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception)
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                                EntryId: entry.EntryId,
                                CorrelationId: entry.CorrelationId
                            );
                        }

                        if (saveFailure.Status == ReceiptMutationStatus.StaleFencingToken)
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.StaleClaim,
                                EntryId: entry.EntryId,
                                CorrelationId: entry.CorrelationId
                            );
                        }

                        if (saveFailure.Status != ReceiptMutationStatus.Updated)
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                                EntryId: entry.EntryId,
                                CorrelationId: entry.CorrelationId
                            );
                        }

                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ExecutionFailed,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId,
                            CommandError: error,
                            ExecutedInThisCall: true
                        );
                    }

                    break;

                default:
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.Busy,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!this.IsAuthorizedForEntry(actor, currentRoute, entry))
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.PermissionDenied
            );
        }

        if (entry.ReceiptResult is null)
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId
            );
        }

        if (entry.DeliveryState == InventoryReceiptDeliveryState.Delivered)
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.Completed,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId,
                Receipt: entry.ReceiptResult,
                ExecutedInThisCall: executedInThisCall,
                DeliveredInThisCall: false,
                DeliveryAlreadyCompleted: true
            );
        }

        var deliveryClaim = await this.store.TryClaimDeliveryAsync(
            entry.EntryId,
            cancellationToken
        );
        switch (deliveryClaim.Status)
        {
            case ReceiptClaimStatus.Busy:
                return new InventoryReceiptRecoveryResult(
                    InventoryReceiptRecoveryOutcome.Busy,
                    EntryId: entry.EntryId,
                    CorrelationId: entry.CorrelationId,
                    ExecutedInThisCall: executedInThisCall
                );

            case ReceiptClaimStatus.NotFound:
                return new InventoryReceiptRecoveryResult(
                    InventoryReceiptRecoveryOutcome.NotFound,
                    EntryId: entry.EntryId,
                    CorrelationId: entry.CorrelationId
                );

            case ReceiptClaimStatus.NotEligible:
                if (deliveryClaim.Entry is null || deliveryClaim.Entry.EntryId != entry.EntryId)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );
                }

                if (
                    deliveryClaim.Entry.DeliveryState == InventoryReceiptDeliveryState.Delivered
                    && deliveryClaim.Entry.ReceiptResult is not null
                )
                {
                    if (!this.IsAuthorizedForEntry(actor, currentRoute, deliveryClaim.Entry))
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.PermissionDenied
                        );
                    }

                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.Completed,
                        EntryId: deliveryClaim.Entry.EntryId,
                        CorrelationId: deliveryClaim.Entry.CorrelationId,
                        Receipt: deliveryClaim.Entry.ReceiptResult,
                        ExecutedInThisCall: executedInThisCall,
                        DeliveredInThisCall: false,
                        DeliveryAlreadyCompleted: true
                    );
                }

                return new InventoryReceiptRecoveryResult(
                    InventoryReceiptRecoveryOutcome.Busy,
                    EntryId: entry.EntryId,
                    CorrelationId: entry.CorrelationId,
                    ExecutedInThisCall: executedInThisCall
                );

            case ReceiptClaimStatus.Claimed:
                if (
                    deliveryClaim.FencingToken <= 0
                    || deliveryClaim.Entry is null
                    || deliveryClaim.Entry.EntryId != entry.EntryId
                    || deliveryClaim.Entry.ReceiptResult is null
                )
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );
                }

                var deliveryToken = deliveryClaim.FencingToken;
                entry = deliveryClaim.Entry;

                cancellationToken.ThrowIfCancellationRequested();
                if (!this.IsAuthorizedForEntry(actor, currentRoute, entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.PermissionDenied
                    );
                }

                var deliveryMessage = new InventoryReceiptDeliveryMessage(
                    TrustedRoute: entry.TrustedRoute,
                    TelegramMessageId: entry.TelegramMessageId,
                    CorrelationId: entry.CorrelationId,
                    DeliveryFencingToken: deliveryToken,
                    Receipt: entry.ReceiptResult
                );

                InventoryReceiptDeliveryAttemptResult deliveryAttempt;
                var deliveryThrew = false;
                try
                {
                    deliveryAttempt = await this.deliveryPort.DeliverAsync(
                        deliveryMessage,
                        cancellationToken
                    );
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    deliveryThrew = true;
                    deliveryAttempt = InventoryReceiptDeliveryAttemptResult.Failed(
                        deliveryExceptionFailureCode
                    );
                }

                if (deliveryAttempt.IsDelivered)
                {
                    ReceiptMutationResult saveDelivered;
                    try
                    {
                        saveDelivered = await this.store.SaveDeliverySucceededAsync(
                            entry.EntryId,
                            deliveryToken,
                            cancellationToken
                        );
                    }
                    catch (OperationCanceledException)
                        when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId
                        );
                    }

                    if (saveDelivered.Status == ReceiptMutationStatus.StaleFencingToken)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.StaleClaim,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId,
                            ExecutedInThisCall: executedInThisCall
                        );
                    }

                    if (saveDelivered.Status != ReceiptMutationStatus.Updated)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                            EntryId: entry.EntryId,
                            CorrelationId: entry.CorrelationId
                        );
                    }

                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.Completed,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId,
                        Receipt: entry.ReceiptResult,
                        ExecutedInThisCall: executedInThisCall,
                        DeliveredInThisCall: true,
                        DeliveryAlreadyCompleted: false
                    );
                }

                var safeFailureCode = deliveryThrew
                    ? deliveryExceptionFailureCode
                    : defaultDeliveryFailureCode;
                ReceiptMutationResult saveDeliveryFailure;
                try
                {
                    saveDeliveryFailure = await this.store.SaveDeliveryFailedAsync(
                        entry.EntryId,
                        deliveryToken,
                        safeFailureCode,
                        cancellationToken
                    );
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );
                }

                if (saveDeliveryFailure.Status == ReceiptMutationStatus.StaleFencingToken)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.StaleClaim,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId,
                        ExecutedInThisCall: executedInThisCall
                    );
                }

                if (saveDeliveryFailure.Status != ReceiptMutationStatus.Updated)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );
                }

                return new InventoryReceiptRecoveryResult(
                    InventoryReceiptRecoveryOutcome.DeliveryFailed,
                    EntryId: entry.EntryId,
                    CorrelationId: entry.CorrelationId,
                    Receipt: entry.ReceiptResult,
                    ExecutedInThisCall: executedInThisCall,
                    DeliveredInThisCall: false,
                    DeliveryAlreadyCompleted: false
                );

            default:
                return new InventoryReceiptRecoveryResult(
                    InventoryReceiptRecoveryOutcome.Busy,
                    EntryId: entry.EntryId,
                    CorrelationId: entry.CorrelationId
                );
        }
    }

    private async Task<InventoryReceiptRecoveryResult> PersistCommitOutcomeUnknownAsync(
        PreparedInventoryReceiptRecord entry,
        long executionToken,
        CancellationToken cancellationToken
    )
    {
        ReceiptMutationResult unknownSave;
        try
        {
            unknownSave = await this.store.SaveCommitOutcomeUnknownAsync(
                entry.EntryId,
                executionToken,
                cancellationToken
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId
            );
        }

        if (unknownSave.Status == ReceiptMutationStatus.StaleFencingToken)
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.StaleClaim,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId
            );
        }

        return new InventoryReceiptRecoveryResult(
            InventoryReceiptRecoveryOutcome.CommitOutcomeUnknown,
            EntryId: entry.EntryId,
            CorrelationId: entry.CorrelationId
        );
    }

    private InventoryReceiptRecoveryResult? ValidateActorAccess(InventoryReceiptActor? actor)
    {
        if (this.actorContext.UserId == Guid.Empty)
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.AuthenticationRequired
            );
        }

        if (
            actor is null
            || !actor.IsAllowed
            || !actor.IsActive
            || actor.VerifiedUserId == Guid.Empty
            || actor.VerifiedUserId != this.actorContext.UserId
            || !this.actorContext.CanMutateDomain
        )
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.PermissionDenied
            );
        }

        return null;
    }

    private bool IsAuthorizedForEntry(
        InventoryReceiptActor actor,
        InventoryReceiptRoute currentRoute,
        PreparedInventoryReceiptRecord entry
    )
    {
        return this.actorContext.UserId != Guid.Empty
            && this.actorContext.CanMutateDomain
            && actor.IsAllowed
            && actor.IsActive
            && actor.VerifiedUserId == this.actorContext.UserId
            && entry.OwnerUserId == this.actorContext.UserId
            && entry.TrustedRoute == currentRoute;
    }

    private static bool IsCanonicalRoute(InventoryReceiptRoute? route)
    {
        if (
            route is null
            || !IsCanonicalSegment(route.BotKey)
            || !IsCanonicalSegment(route.ChatKey)
        )
        {
            return false;
        }

        if (route.ThreadKey is not null && !IsCanonicalSegment(route.ThreadKey))
        {
            return false;
        }

        return true;
    }

    private static bool IsCanonicalSegment(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        return value.Trim().Length == value.Length;
    }

    private static bool IsValidIdempotencyKey(string? idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return false;
        }

        if (idempotencyKey.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        return Encoding.UTF8.GetByteCount(idempotencyKey.AsSpan().Trim())
            <= maxIdempotencyKeyUtf8Bytes;
    }
}
