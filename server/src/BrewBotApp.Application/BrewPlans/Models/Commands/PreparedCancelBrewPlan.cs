namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedCancelBrewPlan(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion,
    string? Reason
);
