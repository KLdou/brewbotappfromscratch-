namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record AssociateBrewUsageTransactionCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    Guid InventoryTransactionId,
    decimal Amount,
    Guid? PlanIngredientId = null,
    string? Notes = null,
    bool ConfirmAssociation = false,
    bool ConfirmTerminalSessionMutation = false,
    bool OutsidePlan = false
);
