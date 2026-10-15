namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanSummary(
    Guid PlanId,
    string Name,
    string Status,
    Guid SourceRecipeVersionId,
    string SourceRecipeName,
    BrewPlanSchedule Schedule,
    Guid CurrentRevisionId,
    Guid? FrozenRevisionId,
    DateTimeOffset? FrozenAt,
    BrewPlanRevisionSummary CurrentRevision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt
);
