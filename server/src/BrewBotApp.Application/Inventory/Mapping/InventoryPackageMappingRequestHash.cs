using System.Globalization;
using System.Security.Cryptography;

namespace BrewBotApp.Application.Inventory.Mapping;

internal static class InventoryPackageMappingRequestHash
{
    private const string hashVersionTag = "MapInventoryPackageCanonical:v1";

    public static string Compute(
        Guid packageId,
        Guid canonicalIngredientId,
        long expectedConcurrencyVersion
    )
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        InventoryRequestHashWriter.AppendRequiredText(hasher, hashVersionTag);
        InventoryRequestHashWriter.AppendRequiredText(hasher, packageId.ToString("D"));
        InventoryRequestHashWriter.AppendRequiredText(hasher, canonicalIngredientId.ToString("D"));
        InventoryRequestHashWriter.AppendRequiredText(
            hasher,
            expectedConcurrencyVersion.ToString(CultureInfo.InvariantCulture)
        );

        return InventoryRequestHashWriter.FinalizeLowerHex(hasher);
    }
}
