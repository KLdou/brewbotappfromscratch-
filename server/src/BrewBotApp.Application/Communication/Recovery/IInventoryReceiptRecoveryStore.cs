using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Communication.Recovery;

public sealed record PreparedInventoryReceiptRecord(
    Guid EntryId,
    Guid OwnerUserId,
    InventoryReceiptRoute TrustedRoute,
    long PrimaryUpdateId,
    long TelegramMessageId,
    Guid CorrelationId,
    InventoryReceiptArguments Arguments,
    string IdempotencyKey,
    InventoryReceiptExecutionState ExecutionState,
    InventoryReceiptDeliveryState DeliveryState,
    long Version,
    RecordInventoryReceiptResult? ReceiptResult = null,
    CommandError? CommandError = null
);

public enum ReceiptJournalPrepareStatus
{
    Created,
    Existing,
    Conflict,
    AccessMismatch,
}

public sealed record ReceiptJournalPrepareResult(
    ReceiptJournalPrepareStatus Status,
    PreparedInventoryReceiptRecord? Entry = null
);

public enum ReceiptJournalLookupStatus
{
    Found,
    NotFound,
    Conflict,
    AccessMismatch,
}

public sealed record ReceiptJournalLookupResult(
    ReceiptJournalLookupStatus Status,
    PreparedInventoryReceiptRecord? Entry = null
);

public enum ReceiptClaimStatus
{
    Claimed,
    Busy,
    NotEligible,
    RecoveryRequired,
    NotFound,
}

public enum ReceiptExecutionClaimMode
{
    InitialOnly,
    AllowRecovery,
}

public sealed record ReceiptClaimResult(
    ReceiptClaimStatus Status,
    long FencingToken = 0,
    PreparedInventoryReceiptRecord? Entry = null
);

public enum ReceiptMutationStatus
{
    Updated,
    StaleFencingToken,
    InvalidState,
    NotFound,
}

public sealed record ReceiptMutationResult(
    ReceiptMutationStatus Status,
    PreparedInventoryReceiptRecord? Entry = null
);

public interface IInventoryReceiptRecoveryStore
{
    Task<ReceiptJournalPrepareResult> PrepareOrGetAsync(
        Guid ownerUserId,
        InventoryReceiptIdentity identity,
        InventoryReceiptArguments arguments,
        string idempotencyKey,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptJournalLookupResult> TryGetByIdentityAsync(
        Guid ownerUserId,
        InventoryReceiptRecoveryLookup lookup,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptClaimResult> TryClaimExecutionAsync(
        Guid entryId,
        ReceiptExecutionClaimMode mode = ReceiptExecutionClaimMode.InitialOnly,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptMutationResult> SaveExecutionSuccessAsync(
        Guid entryId,
        long fencingToken,
        RecordInventoryReceiptResult receipt,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptMutationResult> SaveExecutionFailureAsync(
        Guid entryId,
        long fencingToken,
        CommandError error,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptMutationResult> SaveCommitOutcomeUnknownAsync(
        Guid entryId,
        long fencingToken,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptClaimResult> TryClaimDeliveryAsync(
        Guid entryId,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptMutationResult> SaveDeliverySucceededAsync(
        Guid entryId,
        long fencingToken,
        CancellationToken cancellationToken = default
    );

    Task<ReceiptMutationResult> SaveDeliveryFailedAsync(
        Guid entryId,
        long fencingToken,
        string failureCode,
        CancellationToken cancellationToken = default
    );
}
