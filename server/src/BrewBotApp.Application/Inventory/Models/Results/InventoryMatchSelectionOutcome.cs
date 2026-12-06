namespace BrewBotApp.Application.Inventory.Models.Results;

public enum InventoryMatchSelectionOutcome
{
    AutoSelected = 0,
    ChoiceRequired = 1,
    SplitConfirmationRequired = 2,
    InsufficientPhysicalStock = 3,
    NoUsableStock = 4,
}
