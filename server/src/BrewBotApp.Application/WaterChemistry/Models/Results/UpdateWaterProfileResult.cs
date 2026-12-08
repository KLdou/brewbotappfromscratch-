namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record UpdateWaterProfileResult(
    Guid OperationId,
    WaterProfileDetails Profile,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
