namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedConfirmBrewPlan(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion
);
