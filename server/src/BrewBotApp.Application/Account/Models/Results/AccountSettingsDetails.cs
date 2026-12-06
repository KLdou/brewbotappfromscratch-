namespace BrewBotApp.Application.Account.Models.Results;

public sealed record AccountSettingsDetails(
    Guid Id,
    string TimeZone,
    string Language,
    string UnitSystem,
    string DensityUnit,
    string? DensityMethod,
    Guid? DefaultDensityDeviceId,
    AccountDensityDeviceSummary? DefaultDensityDevice,
    bool RemindersEnabled,
    int RepeatSeconds,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ConcurrencyVersion
);
