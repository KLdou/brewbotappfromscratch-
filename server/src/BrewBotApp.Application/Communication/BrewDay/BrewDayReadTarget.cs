using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Application.Communication.BrewDay;

public sealed record BrewDayReadTarget(
    Guid OwnerUserId,
    InventoryTurnConversationScope? ConversationScope,
    Guid BrewSessionId,
    int RemindersOffset = 0
);
