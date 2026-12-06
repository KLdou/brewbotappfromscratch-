namespace BrewBotApp.Application.Account.Models.Commands;

public sealed record UpdateAccountSettingsCommand(
    string IdempotencyKey,
    long? ExpectedConcurrencyVersion,
    AccountFieldPatch<string> TimeZone = default,
    AccountFieldPatch<string> Language = default,
    AccountFieldPatch<string> UnitSystem = default,
    AccountFieldPatch<string> DensityUnit = default,
    AccountFieldPatch<string> DensityMethod = default,
    AccountFieldPatch<Guid?> DefaultDensityDeviceId = default,
    AccountFieldPatch<bool?> RemindersEnabled = default,
    AccountFieldPatch<int?> RepeatSeconds = default
);
