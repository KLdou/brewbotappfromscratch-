namespace BrewBotApp.Application.Inventory.Matching;

public sealed record InventoryMatchingCanonicalInfo(
    Guid Id,
    Guid? ParentId,
    string Kind,
    string Name,
    bool IsActive
);
