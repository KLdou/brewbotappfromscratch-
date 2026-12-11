namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record RetryBrewPlanCommand(
    string IdempotencyKey,
    Guid SourceBrewPlanId,
    string? Name = null,
    string? Notes = null,
    bool AllowArchivedSource = false
);
