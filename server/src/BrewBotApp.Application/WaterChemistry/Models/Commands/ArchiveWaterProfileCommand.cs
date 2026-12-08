namespace BrewBotApp.Application.WaterChemistry.Models.Commands;

public sealed record ArchiveWaterProfileCommand(
    string IdempotencyKey,
    Guid WaterProfileId,
    long ExpectedConcurrencyVersion,
    string? Reason = null
);
