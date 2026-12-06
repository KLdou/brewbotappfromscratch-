namespace BrewBotApp.Application.Inventory.Models.Results;

public enum InventorySubstitutionAdjustmentStatus
{
    NotApplicable = 0,
    Calculated = 1,
    UnavailableMissingReference = 2,
    UnavailableMissingCandidateProperty = 3,
    UnavailableMissingBoth = 4,
    UnavailableInvalidOrIncompleteInputs = 5,
}
