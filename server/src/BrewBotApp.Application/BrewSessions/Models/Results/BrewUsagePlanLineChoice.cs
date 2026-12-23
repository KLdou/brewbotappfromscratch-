namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewUsagePlanLineChoice(
    Guid PlanIngredientId,
    string OriginalName,
    int Position,
    string Stage,
    decimal Amount,
    string Unit
);
