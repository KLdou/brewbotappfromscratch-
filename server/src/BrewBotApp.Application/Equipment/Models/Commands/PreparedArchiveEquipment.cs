namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record PreparedArchiveEquipment(
    string IdempotencyKey,
    string RequestHash,
    Guid EquipmentId,
    long ExpectedConcurrencyVersion,
    string? Reason
);
