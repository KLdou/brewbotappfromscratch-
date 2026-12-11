namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record PreparedArchiveBrewPlan(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion
);
