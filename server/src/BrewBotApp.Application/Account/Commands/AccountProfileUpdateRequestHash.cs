using BrewBotApp.Application.Account.Models.Commands;

namespace BrewBotApp.Application.Account.Commands;

internal static class AccountProfileUpdateRequestHash
{
    public static string Compute(
        long expectedConcurrencyVersion,
        AccountFieldPatch<string> displayName
    )
    {
        var writer = new AccountRequestHashWriter();
        writer.WriteString("account:update_profile:v1");
        writer.WriteInt64(expectedConcurrencyVersion);
        writer.WriteStringPatch(displayName);
        return writer.ComputeHexDigest();
    }
}
