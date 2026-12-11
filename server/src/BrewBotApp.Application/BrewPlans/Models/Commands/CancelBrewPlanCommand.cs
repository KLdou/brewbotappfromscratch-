namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record CancelBrewPlanCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    string? Reason = null
);
