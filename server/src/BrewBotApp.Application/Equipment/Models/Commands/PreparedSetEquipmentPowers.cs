namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record PreparedSetEquipmentPowers(
    string IdempotencyKey,
    string RequestHash,
    Guid EquipmentId,
    long ExpectedConcurrencyVersion,
    IReadOnlyList<int> PowerWatts
);
