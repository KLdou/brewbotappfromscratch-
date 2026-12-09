namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record ApplyBrewPlanSubstitutionResult(
    Guid OperationId,
    Guid BrewPlanId,
    Guid RevisionId,
    int RevisionNumber,
    long ConcurrencyVersion,
    Guid ReplacedPlanIngredientId,
    BrewPlanIngredient AppliedIngredient,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
