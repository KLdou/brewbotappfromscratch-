using System.Globalization;
using System.Security.Cryptography;

namespace BrewBotApp.Application.Inventory.Packages;

internal static class InventoryPackageArchiveRequestHash
{
    private const string hashVersionTag = "ArchiveInventoryPackage:v1";

    public static string Compute(Guid packageId, long expectedConcurrencyVersion, string? reason)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        InventoryRequestHashWriter.AppendRequiredText(hasher, hashVersionTag);
        InventoryRequestHashWriter.AppendRequiredText(hasher, packageId.ToString("D"));
        InventoryRequestHashWriter.AppendRequiredText(
            hasher,
            expectedConcurrencyVersion.ToString(CultureInfo.InvariantCulture)
        );
        InventoryRequestHashWriter.AppendNullableText(hasher, reason);

        return InventoryRequestHashWriter.FinalizeLowerHex(hasher);
    }
}
