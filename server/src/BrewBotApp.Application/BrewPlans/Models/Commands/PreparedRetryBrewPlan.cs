namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedRetryBrewPlan(
    string IdempotencyKey,
    string RequestHash,
    Guid SourceBrewPlanId,
    string? Name,
    string? Notes,
    bool AllowArchivedSource
);
