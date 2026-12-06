namespace BrewBotApp.Application.Account.Models.Commands;

public sealed record PreparedAccountSettingsUpdate(
    string IdempotencyKey,
    string RequestHash,
    long? ExpectedConcurrencyVersion,
    AccountFieldPatch<string> TimeZone,
    AccountFieldPatch<string> Language,
    AccountFieldPatch<string> UnitSystem,
    AccountFieldPatch<string> DensityUnit,
    AccountFieldPatch<string> DensityMethod,
    AccountFieldPatch<Guid?> DefaultDensityDeviceId,
    AccountFieldPatch<bool?> RemindersEnabled,
    AccountFieldPatch<int?> RepeatSeconds
);
