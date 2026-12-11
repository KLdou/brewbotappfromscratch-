namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public sealed record ArchiveBrewPlanCommand(
    string IdempotencyKey,
    Guid BrewPlanId,
    long ExpectedConcurrencyVersion
);
