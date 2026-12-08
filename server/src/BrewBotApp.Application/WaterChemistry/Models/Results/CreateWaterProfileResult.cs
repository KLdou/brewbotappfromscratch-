namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record CreateWaterProfileResult(
    Guid OperationId,
    WaterProfileDetails Profile,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
