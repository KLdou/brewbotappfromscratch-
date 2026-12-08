namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record ArchiveEquipmentCommand(
    string IdempotencyKey,
    Guid EquipmentId,
    long ExpectedConcurrencyVersion,
    string? Reason = null
);
