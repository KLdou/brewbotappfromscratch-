namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record SetEquipmentPowersCommand(
    string IdempotencyKey,
    Guid EquipmentId,
    long ExpectedConcurrencyVersion,
    IReadOnlyList<int> PowerWatts
);
