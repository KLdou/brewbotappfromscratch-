namespace BrewBotApp.Application.WaterChemistry.Models.Commands;

public sealed record PreparedArchiveWaterProfile(
    string IdempotencyKey,
    string RequestHash,
    Guid WaterProfileId,
    long ExpectedConcurrencyVersion,
    string? Reason
);
