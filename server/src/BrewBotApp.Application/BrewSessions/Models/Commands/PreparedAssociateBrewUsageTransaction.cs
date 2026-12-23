namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedAssociateBrewUsageTransaction(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    Guid InventoryTransactionId,
    decimal Amount,
    Guid? PlanIngredientId,
    string? Notes,
    bool ConfirmAssociation,
    bool ConfirmTerminalSessionMutation,
    bool OutsidePlan = false
);
