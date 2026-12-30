namespace BrewBotApp.Application.Communication.Turns;

public enum InventoryTurnUpdateKind
{
    Unknown = 0,
    TextMessage = 1,
    Voice = 2,
    Photo = 3,
    Document = 4,
    CallbackQuery = 5,
    Other = 6,
}

public sealed record InventoryVerifiedTurnEnvelope(
    Guid CorrelationId,
    Guid ResolvedUserId,
    bool IsIdentityAllowed,
    bool IsIdentityActive,
    InventoryTurnUpdateKind UpdateKind,
    string? Text,
    InventoryTurnConversationScope? ConversationScope = null,
    InventoryTrustedTurnContext? TrustedContext = null
);

public sealed record InventoryTurnControls(
    bool InventoryGroupEnabled,
    bool WritesEnabled,
    string? MutationIdempotencyKey,
    int MaxModelSteps,
    int MaxToolCalls,
    int TotalTokenBudget,
    bool CanonicalGroupEnabled = false
);
