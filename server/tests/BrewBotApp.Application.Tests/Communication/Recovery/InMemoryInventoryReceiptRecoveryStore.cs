using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Recovery;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Tests.Communication.Recovery;

internal sealed class InMemoryInventoryReceiptRecoveryStore : IInventoryReceiptRecoveryStore
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, MutableEntry> entriesById = new();
    private readonly Dictionary<(string BotKey, long UpdateId), Guid> entryIdByUpdate = new();
    private readonly Dictionary<
        (string BotKey, string ChatKey, long TelegramMessageId),
        Guid
    > entryIdByMessage = new();
    private readonly Dictionary<string, Guid> entryIdByIdempotencyKey = new(StringComparer.Ordinal);
    private readonly List<string> eventLog;

    private long nextFencingToken;
    private Exception? nextSaveExecutionSuccessException;

    public InMemoryInventoryReceiptRecoveryStore(List<string>? eventLog = null)
    {
        this.eventLog = eventLog ?? [];
    }

    public int EntryCount
    {
        get
        {
            lock (this.gate)
            {
                return this.entriesById.Count;
            }
        }
    }

    public int PrepareCallCount { get; private set; }
    public int LookupCallCount { get; private set; }
    public int ExecutionClaimCallCount { get; private set; }
    public int DeliveryClaimCallCount { get; private set; }

    public void FailNextSaveExecutionSuccess(Exception exception)
    {
        lock (this.gate)
        {
            this.nextSaveExecutionSuccessException = exception;
        }
    }

    public void ExpireExecutionClaim(Guid entryId)
    {
        lock (this.gate)
        {
            if (this.entriesById.TryGetValue(entryId, out var entry))
            {
                entry.ExecutionClaimExpired = true;
            }
        }
    }

    public void ExpireDeliveryClaim(Guid entryId)
    {
        lock (this.gate)
        {
            if (this.entriesById.TryGetValue(entryId, out var entry))
            {
                entry.DeliveryClaimExpired = true;
            }
        }
    }

    public PreparedInventoryReceiptRecord? GetSnapshot(Guid entryId)
    {
        lock (this.gate)
        {
            return this.entriesById.TryGetValue(entryId, out var entry) ? entry.ToRecord() : null;
        }
    }

    public Task<ReceiptJournalPrepareResult> PrepareOrGetAsync(
        Guid ownerUserId,
        InventoryReceiptIdentity identity,
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.PrepareCallCount++;
            this.eventLog.Add("store:prepare");

            var updateKey = (identity.Route.BotKey, identity.UpdateId);
            var messageKey = (
                identity.Route.BotKey,
                identity.Route.ChatKey,
                identity.TelegramMessageId
            );

            var hasUpdate = this.entryIdByUpdate.TryGetValue(updateKey, out var updateEntryId);
            var hasMessage = this.entryIdByMessage.TryGetValue(messageKey, out var messageEntryId);

            if (hasUpdate && hasMessage && updateEntryId != messageEntryId)
            {
                return Task.FromResult(
                    new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict)
                );
            }

            if (hasUpdate && !hasMessage)
            {
                return Task.FromResult(
                    new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict)
                );
            }

            if (hasUpdate && hasMessage)
            {
                var existing = this.entriesById[updateEntryId];
                if (existing.OwnerUserId != ownerUserId || existing.TrustedRoute != identity.Route)
                {
                    return Task.FromResult(
                        new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.AccessMismatch)
                    );
                }

                return Task.FromResult(
                    new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.Existing,
                        existing.ToRecord()
                    )
                );
            }

            if (!hasUpdate && hasMessage)
            {
                var existing = this.entriesById[messageEntryId];
                if (existing.OwnerUserId != ownerUserId || existing.TrustedRoute != identity.Route)
                {
                    return Task.FromResult(
                        new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.AccessMismatch)
                    );
                }

                this.entryIdByUpdate[updateKey] = existing.EntryId;
                return Task.FromResult(
                    new ReceiptJournalPrepareResult(
                        ReceiptJournalPrepareStatus.Existing,
                        existing.ToRecord()
                    )
                );
            }

            if (this.entryIdByIdempotencyKey.ContainsKey(idempotencyKey))
            {
                return Task.FromResult(
                    new ReceiptJournalPrepareResult(ReceiptJournalPrepareStatus.Conflict)
                );
            }

            var created = new MutableEntry
            {
                EntryId = Guid.NewGuid(),
                OwnerUserId = ownerUserId,
                TrustedRoute = identity.Route,
                PrimaryUpdateId = identity.UpdateId,
                TelegramMessageId = identity.TelegramMessageId,
                CorrelationId = identity.CorrelationId,
                Arguments = arguments,
                IdempotencyKey = idempotencyKey,
                ExecutionState = InventoryReceiptExecutionState.Prepared,
                DeliveryState = InventoryReceiptDeliveryState.NotReady,
                Version = 1,
            };

            this.entriesById[created.EntryId] = created;
            this.entryIdByUpdate[updateKey] = created.EntryId;
            this.entryIdByMessage[messageKey] = created.EntryId;
            this.entryIdByIdempotencyKey[idempotencyKey] = created.EntryId;

            return Task.FromResult(
                new ReceiptJournalPrepareResult(
                    ReceiptJournalPrepareStatus.Created,
                    created.ToRecord()
                )
            );
        }
    }

    public Task<ReceiptJournalLookupResult> TryGetByIdentityAsync(
        Guid ownerUserId,
        InventoryReceiptRecoveryLookup lookup,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.LookupCallCount++;
            this.eventLog.Add("store:lookup");

            var updateKey = (lookup.Route.BotKey, lookup.UpdateId);
            var messageKey = (lookup.Route.BotKey, lookup.Route.ChatKey, lookup.TelegramMessageId);

            var hasUpdate = this.entryIdByUpdate.TryGetValue(updateKey, out var updateEntryId);
            var hasMessage = this.entryIdByMessage.TryGetValue(messageKey, out var messageEntryId);

            if (hasUpdate && hasMessage && updateEntryId != messageEntryId)
            {
                return Task.FromResult(
                    new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict)
                );
            }

            if (hasUpdate && !hasMessage)
            {
                var existingByUpdate = this.entriesById[updateEntryId];
                if (existingByUpdate.TrustedRoute != lookup.Route)
                {
                    return Task.FromResult(
                        new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch)
                    );
                }

                return Task.FromResult(
                    new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Conflict)
                );
            }

            if (!hasUpdate && !hasMessage)
            {
                return Task.FromResult(
                    new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.NotFound)
                );
            }

            var targetId = hasMessage ? messageEntryId : updateEntryId;
            var entry = this.entriesById[targetId];
            if (entry.OwnerUserId != ownerUserId || entry.TrustedRoute != lookup.Route)
            {
                return Task.FromResult(
                    new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.AccessMismatch)
                );
            }

            return Task.FromResult(
                new ReceiptJournalLookupResult(ReceiptJournalLookupStatus.Found, entry.ToRecord())
            );
        }
    }

    public Task<ReceiptClaimResult> TryClaimExecutionAsync(
        Guid entryId,
        ReceiptExecutionClaimMode mode = ReceiptExecutionClaimMode.InitialOnly,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.ExecutionClaimCallCount++;
            this.eventLog.Add("store:claim-exec");

            if (!this.entriesById.TryGetValue(entryId, out var entry))
            {
                return Task.FromResult(new ReceiptClaimResult(ReceiptClaimStatus.NotFound));
            }

            if (
                entry.ExecutionState == InventoryReceiptExecutionState.Succeeded
                || entry.ExecutionState == InventoryReceiptExecutionState.Failed
            )
            {
                return Task.FromResult(
                    new ReceiptClaimResult(ReceiptClaimStatus.NotEligible, Entry: entry.ToRecord())
                );
            }

            if (entry.ExecutionState == InventoryReceiptExecutionState.CommitOutcomeUnknown)
            {
                if (mode != ReceiptExecutionClaimMode.AllowRecovery)
                {
                    return Task.FromResult(
                        new ReceiptClaimResult(
                            ReceiptClaimStatus.RecoveryRequired,
                            Entry: entry.ToRecord()
                        )
                    );
                }
            }
            else if (entry.ExecutionState == InventoryReceiptExecutionState.Executing)
            {
                if (!entry.ExecutionClaimExpired)
                {
                    return Task.FromResult(
                        new ReceiptClaimResult(ReceiptClaimStatus.Busy, Entry: entry.ToRecord())
                    );
                }

                if (mode != ReceiptExecutionClaimMode.AllowRecovery)
                {
                    return Task.FromResult(
                        new ReceiptClaimResult(
                            ReceiptClaimStatus.RecoveryRequired,
                            Entry: entry.ToRecord()
                        )
                    );
                }
            }

            var token = ++this.nextFencingToken;
            entry.ExecutionState = InventoryReceiptExecutionState.Executing;
            entry.ActiveExecutionToken = token;
            entry.ExecutionClaimExpired = false;
            entry.Version++;

            return Task.FromResult(
                new ReceiptClaimResult(ReceiptClaimStatus.Claimed, token, entry.ToRecord())
            );
        }
    }

    public Task<ReceiptMutationResult> SaveExecutionSuccessAsync(
        Guid entryId,
        long fencingToken,
        RecordInventoryReceiptResult receipt,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.eventLog.Add("store:save-exec-success");

            if (this.nextSaveExecutionSuccessException is not null)
            {
                var ex = this.nextSaveExecutionSuccessException;
                this.nextSaveExecutionSuccessException = null;
                throw ex;
            }

            if (!this.entriesById.TryGetValue(entryId, out var entry))
            {
                return Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.NotFound));
            }

            if (
                entry.ExecutionState != InventoryReceiptExecutionState.Executing
                || entry.ActiveExecutionToken != fencingToken
            )
            {
                return Task.FromResult(
                    new ReceiptMutationResult(
                        ReceiptMutationStatus.StaleFencingToken,
                        entry.ToRecord()
                    )
                );
            }

            entry.ExecutionState = InventoryReceiptExecutionState.Succeeded;
            entry.ReceiptResult = receipt;
            entry.CommandError = null;
            entry.DeliveryState = InventoryReceiptDeliveryState.Pending;
            entry.ActiveExecutionToken = 0;
            entry.ExecutionClaimExpired = false;
            entry.Version++;

            return Task.FromResult(
                new ReceiptMutationResult(ReceiptMutationStatus.Updated, entry.ToRecord())
            );
        }
    }

    public Task<ReceiptMutationResult> SaveExecutionFailureAsync(
        Guid entryId,
        long fencingToken,
        CommandError error,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.eventLog.Add("store:save-exec-failure");

            if (!this.entriesById.TryGetValue(entryId, out var entry))
            {
                return Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.NotFound));
            }

            if (
                entry.ExecutionState != InventoryReceiptExecutionState.Executing
                || entry.ActiveExecutionToken != fencingToken
            )
            {
                return Task.FromResult(
                    new ReceiptMutationResult(
                        ReceiptMutationStatus.StaleFencingToken,
                        entry.ToRecord()
                    )
                );
            }

            entry.ExecutionState = InventoryReceiptExecutionState.Failed;
            entry.CommandError = error;
            entry.ReceiptResult = null;
            entry.DeliveryState = InventoryReceiptDeliveryState.NotReady;
            entry.ActiveExecutionToken = 0;
            entry.ExecutionClaimExpired = false;
            entry.Version++;

            return Task.FromResult(
                new ReceiptMutationResult(ReceiptMutationStatus.Updated, entry.ToRecord())
            );
        }
    }

    public Task<ReceiptMutationResult> SaveCommitOutcomeUnknownAsync(
        Guid entryId,
        long fencingToken,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.eventLog.Add("store:save-exec-unknown");

            if (!this.entriesById.TryGetValue(entryId, out var entry))
            {
                return Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.NotFound));
            }

            if (
                entry.ExecutionState != InventoryReceiptExecutionState.Executing
                || entry.ActiveExecutionToken != fencingToken
            )
            {
                return Task.FromResult(
                    new ReceiptMutationResult(
                        ReceiptMutationStatus.StaleFencingToken,
                        entry.ToRecord()
                    )
                );
            }

            entry.ExecutionState = InventoryReceiptExecutionState.CommitOutcomeUnknown;
            entry.ActiveExecutionToken = 0;
            entry.ExecutionClaimExpired = false;
            entry.Version++;

            return Task.FromResult(
                new ReceiptMutationResult(ReceiptMutationStatus.Updated, entry.ToRecord())
            );
        }
    }

    public Task<ReceiptClaimResult> TryClaimDeliveryAsync(
        Guid entryId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.DeliveryClaimCallCount++;
            this.eventLog.Add("store:claim-delivery");

            if (!this.entriesById.TryGetValue(entryId, out var entry))
            {
                return Task.FromResult(new ReceiptClaimResult(ReceiptClaimStatus.NotFound));
            }

            if (
                entry.ExecutionState != InventoryReceiptExecutionState.Succeeded
                || entry.ReceiptResult is null
                || entry.DeliveryState == InventoryReceiptDeliveryState.Delivered
            )
            {
                return Task.FromResult(
                    new ReceiptClaimResult(ReceiptClaimStatus.NotEligible, Entry: entry.ToRecord())
                );
            }

            if (
                entry.DeliveryState == InventoryReceiptDeliveryState.Delivering
                && !entry.DeliveryClaimExpired
            )
            {
                return Task.FromResult(
                    new ReceiptClaimResult(ReceiptClaimStatus.Busy, Entry: entry.ToRecord())
                );
            }

            var token = ++this.nextFencingToken;
            entry.DeliveryState = InventoryReceiptDeliveryState.Delivering;
            entry.ActiveDeliveryToken = token;
            entry.DeliveryClaimExpired = false;
            entry.Version++;

            return Task.FromResult(
                new ReceiptClaimResult(ReceiptClaimStatus.Claimed, token, entry.ToRecord())
            );
        }
    }

    public Task<ReceiptMutationResult> SaveDeliverySucceededAsync(
        Guid entryId,
        long fencingToken,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.eventLog.Add("store:save-delivery-success");

            if (!this.entriesById.TryGetValue(entryId, out var entry))
            {
                return Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.NotFound));
            }

            if (
                entry.DeliveryState != InventoryReceiptDeliveryState.Delivering
                || entry.ActiveDeliveryToken != fencingToken
            )
            {
                return Task.FromResult(
                    new ReceiptMutationResult(
                        ReceiptMutationStatus.StaleFencingToken,
                        entry.ToRecord()
                    )
                );
            }

            entry.DeliveryState = InventoryReceiptDeliveryState.Delivered;
            entry.LastDeliveryFailureCode = null;
            entry.ActiveDeliveryToken = 0;
            entry.DeliveryClaimExpired = false;
            entry.Version++;

            return Task.FromResult(
                new ReceiptMutationResult(ReceiptMutationStatus.Updated, entry.ToRecord())
            );
        }
    }

    public Task<ReceiptMutationResult> SaveDeliveryFailedAsync(
        Guid entryId,
        long fencingToken,
        string failureCode,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (this.gate)
        {
            this.eventLog.Add("store:save-delivery-failure");

            if (!this.entriesById.TryGetValue(entryId, out var entry))
            {
                return Task.FromResult(new ReceiptMutationResult(ReceiptMutationStatus.NotFound));
            }

            if (
                entry.DeliveryState != InventoryReceiptDeliveryState.Delivering
                || entry.ActiveDeliveryToken != fencingToken
            )
            {
                return Task.FromResult(
                    new ReceiptMutationResult(
                        ReceiptMutationStatus.StaleFencingToken,
                        entry.ToRecord()
                    )
                );
            }

            entry.DeliveryState = InventoryReceiptDeliveryState.Failed;
            entry.LastDeliveryFailureCode = failureCode;
            entry.ActiveDeliveryToken = 0;
            entry.DeliveryClaimExpired = false;
            entry.Version++;

            return Task.FromResult(
                new ReceiptMutationResult(ReceiptMutationStatus.Updated, entry.ToRecord())
            );
        }
    }

    public string? GetLastDeliveryFailureCode(Guid entryId)
    {
        lock (this.gate)
        {
            return this.entriesById.TryGetValue(entryId, out var entry)
                ? entry.LastDeliveryFailureCode
                : null;
        }
    }

    private sealed class MutableEntry
    {
        public Guid EntryId { get; init; }
        public Guid OwnerUserId { get; init; }
        public required InventoryReceiptRoute TrustedRoute { get; init; }
        public long PrimaryUpdateId { get; init; }
        public long TelegramMessageId { get; init; }
        public Guid CorrelationId { get; init; }
        public required InventoryReceiptArguments Arguments { get; init; }
        public required string IdempotencyKey { get; init; }
        public InventoryReceiptExecutionState ExecutionState { get; set; }
        public InventoryReceiptDeliveryState DeliveryState { get; set; }
        public long Version { get; set; }
        public RecordInventoryReceiptResult? ReceiptResult { get; set; }
        public CommandError? CommandError { get; set; }
        public long ActiveExecutionToken { get; set; }
        public bool ExecutionClaimExpired { get; set; }
        public long ActiveDeliveryToken { get; set; }
        public bool DeliveryClaimExpired { get; set; }
        public string? LastDeliveryFailureCode { get; set; }

        public PreparedInventoryReceiptRecord ToRecord() =>
            new(
                this.EntryId,
                this.OwnerUserId,
                this.TrustedRoute,
                this.PrimaryUpdateId,
                this.TelegramMessageId,
                this.CorrelationId,
                this.Arguments,
                this.IdempotencyKey,
                this.ExecutionState,
                this.DeliveryState,
                this.Version,
                this.ReceiptResult,
                this.CommandError
            );
    }
}
