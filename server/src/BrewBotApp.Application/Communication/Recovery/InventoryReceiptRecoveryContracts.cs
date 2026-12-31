using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Communication.Recovery;

public sealed record InventoryReceiptRoute(string BotKey, string ChatKey, string? ThreadKey = null);

public sealed record InventoryReceiptActor(Guid VerifiedUserId, bool IsAllowed, bool IsActive);

public sealed record InventoryReceiptIdentity(
    InventoryReceiptRoute Route,
    long UpdateId,
    long TelegramMessageId,
    Guid CorrelationId
);

public sealed record InventoryReceiptRecoveryLookup(
    InventoryReceiptRoute Route,
    long UpdateId,
    long TelegramMessageId
);

public sealed record InventoryReceiptPrepareRequest(
    InventoryReceiptActor Actor,
    InventoryReceiptIdentity Identity,
    InventoryReceiptArguments Arguments,
    string IdempotencyKey
);

public sealed record InventoryReceiptRecoveryRequest(
    InventoryReceiptActor Actor,
    InventoryReceiptRecoveryLookup Lookup
);

public enum InventoryReceiptExecutionState
{
    Prepared,
    Executing,
    CommitOutcomeUnknown,
    Succeeded,
    Failed,
}

public enum InventoryReceiptDeliveryState
{
    NotReady,
    Pending,
    Delivering,
    Failed,
    Delivered,
}

public enum InventoryReceiptRecoveryOutcome
{
    Completed,
    DeliveryFailed,
    CommitOutcomeUnknown,
    ExecutionFailed,
    ResultPersistenceFailed,
    Busy,
    StaleClaim,
    NotFound,
    Conflict,
    AuthenticationRequired,
    PermissionDenied,
    InvalidRequest,
    ReadyForOutbox,
}

public sealed record InventoryReceiptRecoveryResult(
    InventoryReceiptRecoveryOutcome Outcome,
    Guid? EntryId = null,
    Guid? CorrelationId = null,
    RecordInventoryReceiptResult? Receipt = null,
    CommandError? CommandError = null,
    bool ExecutedInThisCall = false,
    bool DeliveredInThisCall = false,
    bool DeliveryAlreadyCompleted = false
)
{
    public InventoryReceiptArguments? PreparedArguments { get; init; }
}
