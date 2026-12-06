namespace BrewBotApp.Application.Account.Models.Results;

public sealed record AccountDensityDeviceSummary(
    Guid DeviceId,
    Guid EquipmentId,
    string EquipmentName,
    string DeviceKind,
    bool IsArchived
);
