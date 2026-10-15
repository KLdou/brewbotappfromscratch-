namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanMetadata(
    Guid PlanId,
    string Name,
    string Status,
    Guid SourceRecipeVersionId,
    string SourceRecipeName,
    BrewPlanSchedule Schedule,
    Guid CurrentRevisionId,
    Guid? FrozenRevisionId,
    DateTimeOffset? FrozenAt,
    string? Notes,
    long ConcurrencyVersion,
    Guid? CurrentCalculationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt
);
