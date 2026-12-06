using System.Text.Json;
using System.Text.Json.Serialization;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryPackageUpdateAuditSnapshot
{
    private const int auditPayloadSchemaVersion = 1;

    public static JsonDocument Serialize(InventoryPackageDetails details)
    {
        var summary = details.Package;
        var payload = new UpdateAuditPayload(
            auditPayloadSchemaVersion,
            new SummaryAuditPayload(
                summary.Id,
                new IngredientAuditPayload(
                    summary.Ingredient.IngredientKind,
                    summary.Ingredient.CanonicalIngredientId
                ),
                summary.CanonicalName,
                summary.OriginalName,
                summary.CurrentAmount,
                summary.Unit,
                summary.PackageState,
                summary.AlphaAcidPercent,
                summary.OpenedOn,
                summary.BestBefore,
                summary.CreatedAt,
                summary.ArchivedAt,
                summary.ConcurrencyVersion
            ),
            details.InitialAmount,
            details.ManufacturerName,
            details.CountryOfOrigin,
            details.Form,
            details.CropYear,
            details.ColorEbc,
            details.ExtractPercent,
            details.ExtractBasis,
            details.MoisturePercent,
            details.ConcentrationPercent,
            details.ConcentrationBasis,
            details.DensityGPerMl,
            details.GrainState,
            details.PurchasedOn,
            details.MilledOn,
            details.StorageLocation,
            details.Notes,
            details.UpdatedAt
        );

        return JsonSerializer.SerializeToDocument(payload);
    }

    public static bool TryParse(
        JsonDocument? document,
        Guid expectedPackageId,
        long expectedConcurrencyVersion,
        out InventoryPackageDetails? details
    )
    {
        details = null;
        if (document is null)
        {
            return false;
        }

        var root = document.RootElement;
        if (
            !InventoryAuditJson.TryReadSchemaVersion(root, auditPayloadSchemaVersion)
            || !root.TryGetProperty("package", out var packageEl)
            || packageEl.ValueKind != JsonValueKind.Object
            || !TryParseSummary(
                packageEl,
                expectedPackageId,
                expectedConcurrencyVersion,
                out var summary
            )
            || !InventoryAuditJson.TryReadRequiredDecimal(
                root,
                "initialAmount",
                0m,
                strictMin: true,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var initialAmount
            )
            || (
                string.Equals(summary!.Unit, "each", StringComparison.Ordinal)
                && decimal.Truncate(initialAmount) != initialAmount
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                root,
                "manufacturerName",
                out var manufacturerName
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                root,
                "countryOfOrigin",
                out var countryOfOrigin
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(root, "form", out var form)
            || !InventoryAuditJson.TryReadNullableInt(root, "cropYear", 1900, out var cropYear)
            || !InventoryAuditJson.TryReadNullableDecimal(
                root,
                "colorEbc",
                0m,
                strictMin: false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var colorEbc
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                root,
                "extractPercent",
                0m,
                strictMin: false,
                100m,
                out var extractPercent
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                root,
                "extractBasis",
                InventoryAuditJson.AllowedExtractBases,
                out var extractBasis
            )
            || (extractPercent is not null && extractBasis is null)
            || !InventoryAuditJson.TryReadNullableDecimal(
                root,
                "moisturePercent",
                0m,
                strictMin: false,
                100m,
                out var moisturePercent
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                root,
                "concentrationPercent",
                0m,
                strictMin: false,
                100m,
                out var concentrationPercent
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                root,
                "concentrationBasis",
                InventoryAuditJson.AllowedConcentrationBases,
                out var concentrationBasis
            )
            || (concentrationPercent is not null && concentrationBasis is null)
            || !InventoryAuditJson.TryReadNullableDecimal(
                root,
                "densityGPerMl",
                0m,
                strictMin: true,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var densityGPerMl
            )
            || !InventoryAuditJson.TryReadNullableEnum(
                root,
                "grainState",
                InventoryAuditJson.AllowedGrainStates,
                out var grainState
            )
            || !InventoryAuditJson.TryReadNullableDateOnly(root, "purchasedOn", out var purchasedOn)
            || !InventoryAuditJson.TryReadNullableDateOnly(root, "milledOn", out var milledOn)
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                root,
                "storageLocation",
                out var storageLocation
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(root, "notes", out var notes)
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                root,
                "updatedAt",
                out var updatedAt
            )
        )
        {
            return false;
        }

        details = new InventoryPackageDetails(
            summary,
            initialAmount,
            manufacturerName,
            countryOfOrigin,
            form,
            cropYear,
            colorEbc,
            extractPercent,
            extractBasis,
            moisturePercent,
            concentrationPercent,
            concentrationBasis,
            densityGPerMl,
            grainState,
            purchasedOn,
            milledOn,
            storageLocation,
            notes,
            updatedAt
        );
        return true;
    }

    private static bool TryParseSummary(
        JsonElement packageEl,
        Guid expectedPackageId,
        long expectedConcurrencyVersion,
        out InventoryPackageSummary? summary
    )
    {
        summary = null;
        if (
            !InventoryAuditJson.TryReadRequiredGuid(packageEl, "id", out var id)
            || id != expectedPackageId
            || !packageEl.TryGetProperty("ingredient", out var ingredientEl)
            || ingredientEl.ValueKind != JsonValueKind.Object
            || !InventoryAuditJson.TryReadNullableEnum(
                ingredientEl,
                "ingredientKind",
                InventoryAuditJson.AllowedIngredientKinds,
                out var ingredientKind
            )
            || !InventoryAuditJson.TryReadNullableGuid(
                ingredientEl,
                "canonicalIngredientId",
                out var canonicalIngredientId
            )
            || !InventoryAuditJson.TryReadNullableNonWhitespaceString(
                packageEl,
                "canonicalName",
                out var canonicalName
            )
            || (canonicalIngredientId is null ? canonicalName is not null : canonicalName is null)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                packageEl,
                "originalName",
                out var originalName
            )
            || !InventoryAuditJson.TryReadRequiredDecimal(
                packageEl,
                "currentAmount",
                0m,
                strictMin: false,
                InventoryAuditJson.MaxNumeric18Scale6,
                out var currentAmount
            )
            || !InventoryAuditJson.TryReadRequiredEnum(
                packageEl,
                "unit",
                InventoryAuditJson.AllowedUnits,
                out var unit
            )
            || (
                string.Equals(unit, "each", StringComparison.Ordinal)
                && decimal.Truncate(currentAmount) != currentAmount
            )
            || !InventoryAuditJson.TryReadRequiredEnum(
                packageEl,
                "packageState",
                InventoryAuditJson.AllowedPackageStates,
                out var packageState
            )
            || !InventoryAuditJson.TryReadNullableDecimal(
                packageEl,
                "alphaAcidPercent",
                0m,
                strictMin: false,
                100m,
                out var alphaAcidPercent
            )
            || !InventoryAuditJson.TryReadNullableDateOnly(packageEl, "openedOn", out var openedOn)
            || (
                openedOn is not null
                && !string.Equals(packageState, "Open", StringComparison.Ordinal)
            )
            || !InventoryAuditJson.TryReadNullableDateOnly(
                packageEl,
                "bestBefore",
                out var bestBefore
            )
            || !InventoryAuditJson.TryReadRequiredDateTimeOffset(
                packageEl,
                "createdAt",
                out var createdAt
            )
            || !packageEl.TryGetProperty("archivedAt", out var archivedAtEl)
            || archivedAtEl.ValueKind != JsonValueKind.Null
            || !packageEl.TryGetProperty("concurrencyVersion", out var versionEl)
            || versionEl.ValueKind != JsonValueKind.Number
            || !versionEl.TryGetInt64(out var concurrencyVersion)
            || concurrencyVersion != expectedConcurrencyVersion
        )
        {
            return false;
        }

        summary = new InventoryPackageSummary(
            id,
            new IngredientIdentity(ingredientKind, canonicalIngredientId),
            canonicalName,
            originalName,
            currentAmount,
            unit,
            packageState,
            alphaAcidPercent,
            openedOn,
            bestBefore,
            createdAt,
            null,
            concurrencyVersion
        );
        return true;
    }

    private sealed record UpdateAuditPayload(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("package")] SummaryAuditPayload Package,
        [property: JsonPropertyName("initialAmount")] decimal InitialAmount,
        [property: JsonPropertyName("manufacturerName")] string? ManufacturerName,
        [property: JsonPropertyName("countryOfOrigin")] string? CountryOfOrigin,
        [property: JsonPropertyName("form")] string? Form,
        [property: JsonPropertyName("cropYear")] int? CropYear,
        [property: JsonPropertyName("colorEbc")] decimal? ColorEbc,
        [property: JsonPropertyName("extractPercent")] decimal? ExtractPercent,
        [property: JsonPropertyName("extractBasis")] string? ExtractBasis,
        [property: JsonPropertyName("moisturePercent")] decimal? MoisturePercent,
        [property: JsonPropertyName("concentrationPercent")] decimal? ConcentrationPercent,
        [property: JsonPropertyName("concentrationBasis")] string? ConcentrationBasis,
        [property: JsonPropertyName("densityGPerMl")] decimal? DensityGPerMl,
        [property: JsonPropertyName("grainState")] string? GrainState,
        [property: JsonPropertyName("purchasedOn")] DateOnly? PurchasedOn,
        [property: JsonPropertyName("milledOn")] DateOnly? MilledOn,
        [property: JsonPropertyName("storageLocation")] string? StorageLocation,
        [property: JsonPropertyName("notes")] string? Notes,
        [property: JsonPropertyName("updatedAt")] DateTimeOffset UpdatedAt
    );

    private sealed record SummaryAuditPayload(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("ingredient")] IngredientAuditPayload Ingredient,
        [property: JsonPropertyName("canonicalName")] string? CanonicalName,
        [property: JsonPropertyName("originalName")] string OriginalName,
        [property: JsonPropertyName("currentAmount")] decimal CurrentAmount,
        [property: JsonPropertyName("unit")] string Unit,
        [property: JsonPropertyName("packageState")] string PackageState,
        [property: JsonPropertyName("alphaAcidPercent")] decimal? AlphaAcidPercent,
        [property: JsonPropertyName("openedOn")] DateOnly? OpenedOn,
        [property: JsonPropertyName("bestBefore")] DateOnly? BestBefore,
        [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("archivedAt")] DateTimeOffset? ArchivedAt,
        [property: JsonPropertyName("concurrencyVersion")] long ConcurrencyVersion
    );

    private sealed record IngredientAuditPayload(
        [property: JsonPropertyName("ingredientKind")] string? IngredientKind,
        [property: JsonPropertyName("canonicalIngredientId")] Guid? CanonicalIngredientId
    );
}
