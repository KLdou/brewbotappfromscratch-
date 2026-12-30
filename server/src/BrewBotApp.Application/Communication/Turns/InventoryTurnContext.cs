namespace BrewBotApp.Application.Communication.Turns;

public sealed record InventoryTurnConversationScope(
    string BotKey,
    string ChatKey,
    string ChannelOrThreadKey
);

public sealed record InventoryKnownIngredient(
    Guid CanonicalIngredientId,
    string? IngredientKind,
    string Name
);

public abstract record InventoryTurnContextSelection;

public sealed record KnownIngredientTurnSelection(InventoryKnownIngredient? Ingredient)
    : InventoryTurnContextSelection;

public sealed record SelectedPackageTurnSelection(
    Guid? SelectedPackageId,
    IReadOnlyList<Guid>? KnownPackageIds
) : InventoryTurnContextSelection;

public sealed record PendingReceiptClarificationTurnSelection(InventoryKnownIngredient? Ingredient)
    : InventoryTurnContextSelection;

public sealed record InventoryTrustedTurnContext(
    Guid OwnerUserId,
    InventoryTurnConversationScope? ConversationScope,
    InventoryTurnContextSelection? Selection
);

public abstract record InventoryTurnModelContext;

public sealed record KnownIngredientModelContext(InventoryKnownIngredient Ingredient)
    : InventoryTurnModelContext;

public sealed record SelectedPackageModelContext(Guid SelectedPackageId)
    : InventoryTurnModelContext;

public sealed record PendingReceiptClarificationModelContext(InventoryKnownIngredient Ingredient)
    : InventoryTurnModelContext;
