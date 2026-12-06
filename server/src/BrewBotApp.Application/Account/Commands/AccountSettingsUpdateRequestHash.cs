using BrewBotApp.Application.Account.Models.Commands;

namespace BrewBotApp.Application.Account.Commands;

internal static class AccountSettingsUpdateRequestHash
{
    public static string Compute(
        long? expectedConcurrencyVersion,
        AccountFieldPatch<string> timeZone,
        AccountFieldPatch<string> language,
        AccountFieldPatch<string> unitSystem,
        AccountFieldPatch<string> densityUnit,
        AccountFieldPatch<string> densityMethod,
        AccountFieldPatch<Guid?> defaultDensityDeviceId,
        AccountFieldPatch<bool?> remindersEnabled,
        AccountFieldPatch<int?> repeatSeconds
    )
    {
        var writer = new AccountRequestHashWriter();
        writer.WriteString("account:update_settings:v1");
        writer.WriteNullableInt64(expectedConcurrencyVersion);
        writer.WriteStringPatch(timeZone);
        writer.WriteStringPatch(language);
        writer.WriteStringPatch(unitSystem);
        writer.WriteStringPatch(densityUnit);
        writer.WriteStringPatch(densityMethod);
        writer.WriteGuidPatch(defaultDensityDeviceId);
        writer.WriteBoolPatch(remindersEnabled);
        writer.WriteInt32Patch(repeatSeconds);
        return writer.ComputeHexDigest();
    }
}
