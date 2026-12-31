using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Communication.Turns;

public enum InventoryTurnOutcome
{
    TextReply = 1,
    StockDetailed = 2,
    ReceiptCommitted = 3,
    AuthenticationRequired = 4,
    PermissionDenied = 5,
    UnsupportedUpdateKind = 6,
    UnsupportedCommand = 7,
    InvalidRequest = 8,
    ProposalRejected = 9,
    ApplicationFailed = 10,
    ModelFailed = 11,
    TokenBudgetExhausted = 12,
    IterationLimitExceeded = 13,
    ClarificationRequired = 14,
    ReceiptProposed = 15,
}

public enum CanonicalResolutionStopReason
{
    NoMatch = 1,
    Ambiguous = 2,
    MissingCandidate = 3,
    InactiveCandidate = 4,
    InvalidCandidate = 5,
    InconsistentUniquePage = 6,
}

public enum InventoryTurnContextClarificationReason
{
    MissingSelection = 1,
    InvalidKnownIngredient = 2,
    MissingSelectedPackage = 3,
    UnknownSelectedPackage = 4,
    InvalidPackageCandidates = 5,
}

public sealed record InventoryTextTurnResult(
    InventoryTurnOutcome Outcome,
    Guid CorrelationId,
    string? ReplyText,
    InventoryDetailedPage? DetailedPage,
    InventoryPackageHistoryPage? PackageHistoryPage,
    RecordInventoryReceiptResult? CommittedReceipt,
    QueryError? QueryError,
    CommandError? CommandError,
    InventoryToolBindingErrorCode? BindingErrorCode,
    InventoryTurnTokenTotals TokenUsage,
    int ModelStepsExecuted,
    int ToolCallsDispatched,
    IReadOnlyList<InventoryToolProposalTraceEntry> ProposalTrace,
    IReadOnlyList<InventoryToolDispatchTraceEntry> DispatchTrace,
    CanonicalIngredientSearchPage? CanonicalSearchPage = null,
    CanonicalResolutionStopReason? ClarificationReason = null,
    InventoryTurnContextClarificationReason? ContextClarificationReason = null
)
{
    public InventoryReceiptArguments? ProposedReceipt { get; init; }
}
