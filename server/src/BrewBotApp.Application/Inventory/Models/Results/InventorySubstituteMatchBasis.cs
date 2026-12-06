namespace BrewBotApp.Application.Inventory.Models.Results;

public enum InventorySubstituteMatchBasis
{
    HierarchyDescendant = 0,
    HierarchySibling = 1,
    HierarchyParent = 2,
    SharedTags = 3,
}
