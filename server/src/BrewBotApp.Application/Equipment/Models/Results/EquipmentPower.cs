namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentPower(
    Guid PowerId,
    int Watts,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ConcurrencyVersion,
    DateTimeOffset? ArchivedAt
);
