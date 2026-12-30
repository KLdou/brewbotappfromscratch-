namespace BrewBotApp.Application.Communication.Turns;

public enum InventoryTurnTraceTool
{
    Unknown = 0,
    InventoryGetDetailed = 1,
    InventoryListPackageHistory = 2,
    InventoryRecordReceipt = 3,
    CanonicalSearchIngredients = 4,
}

public enum InventoryToolProposalOutcome
{
    Accepted = 1,
    RejectedInvalidUsage = 2,
    RejectedBudgetExceeded = 3,
    RejectedToolAllowanceExhausted = 4,
    RejectedInvalidCallId = 5,
    RejectedDuplicateCallId = 6,
    RejectedToolNotAvailable = 7,
    RejectedInvalidArguments = 8,
    RejectedMutationLimitExceeded = 9,
    RejectedMalformedProposal = 10,
    RejectedCanonicalBindingMismatch = 11,
    RejectedContextConstraintMismatch = 12,
}

public enum InventoryToolDispatchOutcome
{
    Succeeded = 1,
    ApplicationFailed = 2,
}

public sealed record InventoryToolProposalTraceEntry(
    Guid CorrelationId,
    int Ordinal,
    InventoryTurnTraceTool Tool,
    InventoryToolProposalOutcome Outcome
);

public sealed record InventoryToolDispatchTraceEntry(
    Guid CorrelationId,
    int Ordinal,
    InventoryTurnTraceTool Tool,
    InventoryToolDispatchOutcome Outcome
);

public sealed record InventoryTurnTokenTotals(long ActualTokens, long EstimatedTokens)
{
    public static InventoryTurnTokenTotals Zero { get; } = new(0, 0);

    public long TotalTokens =>
        this.EstimatedTokens > 0 && this.ActualTokens > long.MaxValue - this.EstimatedTokens
            ? long.MaxValue
            : this.ActualTokens + this.EstimatedTokens;
}
