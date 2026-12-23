namespace BrewBotApp.Application.BrewSessions.Models.Results;

public enum BrewIngredientUsageOperationStatus
{
    Committed = 0,
    InsufficientPhysicalStock = 1,
    ConfirmationRequired = 2,
    PlanIngredientChoiceRequired = 3,
}
