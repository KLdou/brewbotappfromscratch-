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

    public Task<InventoryReceiptRecoveryResult> ExecutePreparedAsync(
        InventoryReceiptPrepareRequest request,
        CancellationToken cancellationToken = default
    ) =>
        ExecutePreparedCoreAsync(
            this.actorContext,
            this.store,
            this.toolAdapter,
            this.deliveryPort,
            request,
            cancellationToken
        );

    public Task<InventoryReceiptRecoveryResult> RecoverAsync(
        InventoryReceiptRecoveryRequest request,
        CancellationToken cancellationToken = default
    ) =>
        RecoverCoreAsync(
            this.actorContext,
            this.store,
            this.toolAdapter,
            this.deliveryPort,
            request,
            cancellationToken
        );

    internal static async Task<InventoryReceiptRecoveryResult> ExecutePreparedCoreAsync(
        IApplicationActorContext actorContext,
        IInventoryReceiptRecoveryStore store,
        IInventoryToolAdapter toolAdapter,
        IInventoryReceiptDeliveryPort? deliveryPort,
        InventoryReceiptPrepareRequest request,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);

        var authFailure = ValidateActorAccess(actorContext, request.Actor);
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

        var prepareResult = await store.PrepareOrGetAsync(
            actorContext.UserId,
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

                var entry = prepareResult.Entry;
                if (!IsAuthorizedForEntry(actorContext, request.Actor, canonicalRoute, entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.PermissionDenied
                    );
                }

                if (entry.TelegramMessageId != request.Identity.TelegramMessageId)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.Conflict
                    );
                }

                if (!IsValidPersistedEntry(entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                    );
                }

                if (
                    prepareResult.Status == ReceiptJournalPrepareStatus.Created
                    && (
                        entry.PrimaryUpdateId != request.Identity.UpdateId
                        || entry.CorrelationId != request.Identity.CorrelationId
                        || entry.Arguments != request.Arguments
                        || !string.Equals(
                            entry.IdempotencyKey,
                            normalizedKey,
                            StringComparison.Ordinal
                        )
                        || entry.ExecutionState != InventoryReceiptExecutionState.Prepared
                        || entry.DeliveryState != InventoryReceiptDeliveryState.NotReady
                        || entry.ReceiptResult is not null
                    )
                )
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                    );
                }

                return await ContinueEntryAsync(
                    actorContext,
                    store,
                    toolAdapter,
                    deliveryPort,
                    entry,
                    request.Actor,
                    canonicalRoute,
                    allowExecutionRecovery: false,
                    cancellationToken
                );

            default:
                return new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.Conflict);
        }
    }

    internal static async Task<InventoryReceiptRecoveryResult> RecoverCoreAsync(
        IApplicationActorContext actorContext,
        IInventoryReceiptRecoveryStore store,
        IInventoryToolAdapter toolAdapter,
        IInventoryReceiptDeliveryPort? deliveryPort,
        InventoryReceiptRecoveryRequest request,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);

        var authFailure = ValidateActorAccess(actorContext, request.Actor);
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
        var lookupResult = await store.TryGetByIdentityAsync(
            actorContext.UserId,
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
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                    );
                }

                var entry = lookupResult.Entry;
                if (!IsAuthorizedForEntry(actorContext, request.Actor, canonicalRoute, entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.PermissionDenied
                    );
                }

                if (entry.TelegramMessageId != request.Lookup.TelegramMessageId)
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.Conflict
                    );
                }

                if (!IsValidPersistedEntry(entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                    );
                }

                return await ContinueEntryAsync(
                    actorContext,
                    store,
                    toolAdapter,
                    deliveryPort,
                    entry,
                    request.Actor,
                    canonicalRoute,
                    allowExecutionRecovery: true,
                    cancellationToken
                );

            default:
                return new InventoryReceiptRecoveryResult(InventoryReceiptRecoveryOutcome.Conflict);
        }
    }

    private static async Task<InventoryReceiptRecoveryResult> ContinueEntryAsync(
        IApplicationActorContext actorContext,
        IInventoryReceiptRecoveryStore store,
        IInventoryToolAdapter toolAdapter,
        IInventoryReceiptDeliveryPort? deliveryPort,
        PreparedInventoryReceiptRecord entry,
        InventoryReceiptActor actor,
        InventoryReceiptRoute currentRoute,
        bool allowExecutionRecovery,
        CancellationToken cancellationToken
    )
    {
        var winningEntry = entry;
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
            var claim = await store.TryClaimExecutionAsync(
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
                        deliveryPort is null
                            ? InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                            : InventoryReceiptRecoveryOutcome.NotFound,
                        EntryId: entry.EntryId,
                        CorrelationId: entry.CorrelationId
                    );

                case ReceiptClaimStatus.NotEligible:
                    if (claim.Entry is null || claim.Entry.EntryId != entry.EntryId)
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                        );
                    }

                    if (!IsAuthorizedForEntry(actorContext, actor, currentRoute, claim.Entry))
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.PermissionDenied
                        );
                    }

                    if (!MatchesWinningEntryIdentityAndPayload(winningEntry, claim.Entry))
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                        );
                    }

                    entry = claim.Entry;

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
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                        );
                    }

                    if (!IsAuthorizedForEntry(actorContext, actor, currentRoute, claim.Entry))
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.PermissionDenied
                        );
                    }

                    if (
                        !MatchesWinningEntryIdentityAndPayload(winningEntry, claim.Entry)
                        || claim.Entry.Version <= winningEntry.Version
                        || claim.Entry.ExecutionState != InventoryReceiptExecutionState.Executing
                        || claim.Entry.DeliveryState != InventoryReceiptDeliveryState.NotReady
                        || claim.Entry.ReceiptResult is not null
                    )
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                        );
                    }

                    var executionToken = claim.FencingToken;
                    entry = claim.Entry;

                    cancellationToken.ThrowIfCancellationRequested();
                    if (!IsAuthorizedForEntry(actorContext, actor, currentRoute, entry))
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.PermissionDenied
                        );
                    }

                    CommandResult<RecordInventoryReceiptResult> commandResult;
                    try
                    {
                        commandResult = await toolAdapter.RecordReceiptAsync(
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
                        return await PersistCommitOutcomeUnknownAsync(
                            store,
                            entry,
                            executionToken,
                            cancellationToken
                        );
                    }
                    catch (Exception)
                    {
                        return await PersistCommitOutcomeUnknownAsync(
                            store,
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
                            saveSuccess = await store.SaveExecutionSuccessAsync(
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
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                            );
                        }

                        if (
                            !IsAuthorizedForEntry(
                                actorContext,
                                actor,
                                currentRoute,
                                saveSuccess.Entry
                            )
                        )
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.PermissionDenied
                            );
                        }

                        if (
                            !MatchesWinningEntryIdentityAndPayload(winningEntry, saveSuccess.Entry)
                            || saveSuccess.Entry.Version <= entry.Version
                            || saveSuccess.Entry.ExecutionState
                                != InventoryReceiptExecutionState.Succeeded
                            || saveSuccess.Entry.ReceiptResult != commandResult.Value
                            || saveSuccess.Entry.CommandError is not null
                        )
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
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
                            saveFailure = await store.SaveExecutionFailureAsync(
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

                        if (saveFailure.Entry is null || saveFailure.Entry.EntryId != entry.EntryId)
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                            );
                        }

                        if (
                            !IsAuthorizedForEntry(
                                actorContext,
                                actor,
                                currentRoute,
                                saveFailure.Entry
                            )
                        )
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.PermissionDenied
                            );
                        }

                        if (
                            !MatchesWinningEntryIdentityAndPayload(winningEntry, saveFailure.Entry)
                            || saveFailure.Entry.Version <= entry.Version
                            || saveFailure.Entry.ExecutionState
                                != InventoryReceiptExecutionState.Failed
                            || saveFailure.Entry.DeliveryState
                                != InventoryReceiptDeliveryState.NotReady
                            || saveFailure.Entry.ReceiptResult is not null
                            || saveFailure.Entry.CommandError != error
                        )
                        {
                            return new InventoryReceiptRecoveryResult(
                                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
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
        if (!IsAuthorizedForEntry(actorContext, actor, currentRoute, entry))
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.PermissionDenied
            );
        }

        if (
            entry.ExecutionState != InventoryReceiptExecutionState.Succeeded
            || entry.ReceiptResult is null
            || entry.CommandError is not null
        )
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId
            );
        }

        if (deliveryPort is null)
        {
            return BuildOutboxResult(entry, executedInThisCall);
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

        var deliveryClaim = await store.TryClaimDeliveryAsync(entry.EntryId, cancellationToken);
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
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                    );
                }

                if (
                    deliveryClaim.Entry.DeliveryState == InventoryReceiptDeliveryState.Delivered
                    && deliveryClaim.Entry.ReceiptResult is not null
                )
                {
                    if (
                        !IsAuthorizedForEntry(
                            actorContext,
                            actor,
                            currentRoute,
                            deliveryClaim.Entry
                        )
                    )
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.PermissionDenied
                        );
                    }

                    if (
                        !MatchesWinningEntryIdentityAndPayload(winningEntry, deliveryClaim.Entry)
                        || deliveryClaim.Entry.ExecutionState
                            != InventoryReceiptExecutionState.Succeeded
                        || deliveryClaim.Entry.ReceiptResult != entry.ReceiptResult
                        || deliveryClaim.Entry.CommandError is not null
                    )
                    {
                        return new InventoryReceiptRecoveryResult(
                            InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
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
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                    );
                }

                if (!IsAuthorizedForEntry(actorContext, actor, currentRoute, deliveryClaim.Entry))
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.PermissionDenied
                    );
                }

                if (
                    !MatchesWinningEntryIdentityAndPayload(winningEntry, deliveryClaim.Entry)
                    || deliveryClaim.Entry.ExecutionState
                        != InventoryReceiptExecutionState.Succeeded
                    || deliveryClaim.Entry.DeliveryState != InventoryReceiptDeliveryState.Delivering
                    || deliveryClaim.Entry.ReceiptResult != entry.ReceiptResult
                    || deliveryClaim.Entry.CommandError is not null
                )
                {
                    return new InventoryReceiptRecoveryResult(
                        InventoryReceiptRecoveryOutcome.ResultPersistenceFailed
                    );
                }

                var deliveryToken = deliveryClaim.FencingToken;
                entry = deliveryClaim.Entry;

                cancellationToken.ThrowIfCancellationRequested();
                if (!IsAuthorizedForEntry(actorContext, actor, currentRoute, entry))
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
                    Receipt: entry.ReceiptResult!
                );

                InventoryReceiptDeliveryAttemptResult deliveryAttempt;
                var deliveryThrew = false;
                try
                {
                    deliveryAttempt = await deliveryPort.DeliverAsync(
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
                        saveDelivered = await store.SaveDeliverySucceededAsync(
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
                    saveDeliveryFailure = await store.SaveDeliveryFailedAsync(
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

    private static InventoryReceiptRecoveryResult BuildOutboxResult(
        PreparedInventoryReceiptRecord entry,
        bool executedInThisCall
    ) =>
        entry.DeliveryState switch
        {
            InventoryReceiptDeliveryState.Pending => new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.ReadyForOutbox,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId,
                Receipt: entry.ReceiptResult,
                ExecutedInThisCall: executedInThisCall,
                DeliveredInThisCall: false,
                DeliveryAlreadyCompleted: false
            )
            {
                PreparedArguments = entry.Arguments,
            },
            InventoryReceiptDeliveryState.Delivered => new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.Completed,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId,
                Receipt: entry.ReceiptResult,
                ExecutedInThisCall: executedInThisCall,
                DeliveredInThisCall: false,
                DeliveryAlreadyCompleted: true
            ),
            InventoryReceiptDeliveryState.Delivering => new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.Busy,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId,
                ExecutedInThisCall: executedInThisCall
            ),
            _ => new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.ResultPersistenceFailed,
                EntryId: entry.EntryId,
                CorrelationId: entry.CorrelationId
            ),
        };

    private static async Task<InventoryReceiptRecoveryResult> PersistCommitOutcomeUnknownAsync(
        IInventoryReceiptRecoveryStore store,
        PreparedInventoryReceiptRecord entry,
        long executionToken,
        CancellationToken cancellationToken
    )
    {
        ReceiptMutationResult unknownSave;
        try
        {
            unknownSave = await store.SaveCommitOutcomeUnknownAsync(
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

    private static InventoryReceiptRecoveryResult? ValidateActorAccess(
        IApplicationActorContext actorContext,
        InventoryReceiptActor? actor
    )
    {
        if (actorContext.UserId == Guid.Empty)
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
            || actor.VerifiedUserId != actorContext.UserId
            || !actorContext.CanMutateDomain
        )
        {
            return new InventoryReceiptRecoveryResult(
                InventoryReceiptRecoveryOutcome.PermissionDenied
            );
        }

        return null;
    }

    private static bool IsAuthorizedForEntry(
        IApplicationActorContext actorContext,
        InventoryReceiptActor actor,
        InventoryReceiptRoute currentRoute,
        PreparedInventoryReceiptRecord entry
    )
    {
        return actorContext.UserId != Guid.Empty
            && actorContext.CanMutateDomain
            && actor.IsAllowed
            && actor.IsActive
            && actor.VerifiedUserId == actorContext.UserId
            && entry.OwnerUserId == actorContext.UserId
            && entry.TrustedRoute == currentRoute;
    }

    private static bool IsValidPersistedEntry(PreparedInventoryReceiptRecord? entry) =>
        entry is not null
        && entry.EntryId != Guid.Empty
        && entry.OwnerUserId != Guid.Empty
        && IsCanonicalRoute(entry.TrustedRoute)
        && entry.PrimaryUpdateId > 0
        && entry.TelegramMessageId > 0
        && entry.CorrelationId != Guid.Empty
        && entry.Arguments is not null
        && IsValidIdempotencyKey(entry.IdempotencyKey)
        && entry.Version > 0
        && Enum.IsDefined(entry.ExecutionState)
        && Enum.IsDefined(entry.DeliveryState)
        && IsConsistentPersistedState(entry);

    private static bool IsConsistentPersistedState(PreparedInventoryReceiptRecord entry) =>
        entry.ExecutionState switch
        {
            InventoryReceiptExecutionState.Prepared
            or InventoryReceiptExecutionState.Executing
            or InventoryReceiptExecutionState.CommitOutcomeUnknown => entry.DeliveryState
                == InventoryReceiptDeliveryState.NotReady
                && entry.ReceiptResult is null
                && entry.CommandError is null,
            InventoryReceiptExecutionState.Failed => entry.DeliveryState
                == InventoryReceiptDeliveryState.NotReady
                && entry.ReceiptResult is null
                && IsValidCommandError(entry.CommandError),
            InventoryReceiptExecutionState.Succeeded => entry.DeliveryState
                != InventoryReceiptDeliveryState.NotReady
                && entry.ReceiptResult is not null
                && entry.CommandError is null,
            _ => false,
        };

    private static bool IsValidCommandError(CommandError? error) =>
        error is not null && Enum.IsDefined(error.Kind);

    private static bool MatchesWinningEntryIdentityAndPayload(
        PreparedInventoryReceiptRecord expected,
        PreparedInventoryReceiptRecord candidate
    ) =>
        candidate.EntryId == expected.EntryId
        && candidate.OwnerUserId == expected.OwnerUserId
        && candidate.TrustedRoute == expected.TrustedRoute
        && candidate.PrimaryUpdateId == expected.PrimaryUpdateId
        && candidate.TelegramMessageId == expected.TelegramMessageId
        && candidate.CorrelationId == expected.CorrelationId
        && candidate.Arguments == expected.Arguments
        && string.Equals(
            candidate.IdempotencyKey,
            expected.IdempotencyKey,
            StringComparison.Ordinal
        )
        && IsValidPersistedEntry(candidate);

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
