using System.Globalization;
using System.Security.Cryptography;
using BrewBotApp.Application.Inventory.Models.Commands;

namespace BrewBotApp.Application.Inventory.Packages;

internal static class InventoryPackageUpdateRequestHash
{
    private const string hashVersionTag = "UpdateInventoryPackage:v1";

    public static string Compute(
        Guid packageId,
        long expectedConcurrencyVersion,
        InventoryFieldPatch<string> originalName,
        InventoryFieldPatch<string> ingredientKind,
        InventoryFieldPatch<string> manufacturerName,
        InventoryFieldPatch<string> countryOfOrigin,
        InventoryFieldPatch<string> form,
        InventoryFieldPatch<int?> cropYear,
        InventoryFieldPatch<decimal?> alphaAcidPercent,
        InventoryFieldPatch<decimal?> colorEbc,
        InventoryFieldPatch<decimal?> extractPercent,
        InventoryFieldPatch<string> extractBasis,
        InventoryFieldPatch<decimal?> moisturePercent,
        InventoryFieldPatch<decimal?> concentrationPercent,
        InventoryFieldPatch<string> concentrationBasis,
        InventoryFieldPatch<decimal?> densityGPerMl,
        InventoryFieldPatch<string> grainState,
        InventoryFieldPatch<string> packageState,
        InventoryFieldPatch<DateOnly?> purchasedOn,
        InventoryFieldPatch<DateOnly?> openedOn,
        InventoryFieldPatch<DateOnly?> bestBefore,
        InventoryFieldPatch<DateOnly?> milledOn,
        InventoryFieldPatch<string> storageLocation,
        InventoryFieldPatch<string> notes
    )
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        InventoryRequestHashWriter.AppendRequiredText(hasher, hashVersionTag);
        InventoryRequestHashWriter.AppendRequiredText(hasher, packageId.ToString("D"));
        InventoryRequestHashWriter.AppendRequiredText(
            hasher,
            expectedConcurrencyVersion.ToString(CultureInfo.InvariantCulture)
        );
        AppendStringPatch(hasher, originalName);
        AppendStringPatch(hasher, ingredientKind);
        AppendStringPatch(hasher, manufacturerName);
        AppendStringPatch(hasher, countryOfOrigin);
        AppendStringPatch(hasher, form);
        AppendIntPatch(hasher, cropYear);
        AppendDecimalPatch(hasher, alphaAcidPercent);
        AppendDecimalPatch(hasher, colorEbc);
        AppendDecimalPatch(hasher, extractPercent);
        AppendStringPatch(hasher, extractBasis);
        AppendDecimalPatch(hasher, moisturePercent);
        AppendDecimalPatch(hasher, concentrationPercent);
        AppendStringPatch(hasher, concentrationBasis);
        AppendDecimalPatch(hasher, densityGPerMl);
        AppendStringPatch(hasher, grainState);
        AppendStringPatch(hasher, packageState);
        AppendDatePatch(hasher, purchasedOn);
        AppendDatePatch(hasher, openedOn);
        AppendDatePatch(hasher, bestBefore);
        AppendDatePatch(hasher, milledOn);
        AppendStringPatch(hasher, storageLocation);
        AppendStringPatch(hasher, notes);

        return InventoryRequestHashWriter.FinalizeLowerHex(hasher);
    }

    private static void AppendStringPatch(
        IncrementalHash hasher,
        InventoryFieldPatch<string> patch
    ) => InventoryRequestHashWriter.AppendPatch(hasher, patch, static v => v);

    private static void AppendIntPatch(IncrementalHash hasher, InventoryFieldPatch<int?> patch) =>
        InventoryRequestHashWriter.AppendPatch(
            hasher,
            patch,
            static v => v!.Value.ToString(CultureInfo.InvariantCulture)
        );

    private static void AppendDecimalPatch(
        IncrementalHash hasher,
        InventoryFieldPatch<decimal?> patch
    ) =>
        InventoryRequestHashWriter.AppendPatch(
            hasher,
            patch,
            static v =>
                v!.Value.ToString("0.############################", CultureInfo.InvariantCulture)
        );

    private static void AppendDatePatch(
        IncrementalHash hasher,
        InventoryFieldPatch<DateOnly?> patch
    ) =>
        InventoryRequestHashWriter.AppendPatch(
            hasher,
            patch,
            static v => v!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        );
}
