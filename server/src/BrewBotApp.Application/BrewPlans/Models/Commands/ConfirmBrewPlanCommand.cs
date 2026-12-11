namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record ConfirmBrewPlanCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion
);
