using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class BrewSessionUsageAuditSnapshots
{
    private const int legacySchemaVersion = 1;
    private const int currentSchemaVersion = 2;

    public static JsonDocument CreateOperationAudit(BrewIngredientUsageOperationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", currentSchemaVersion);
            writer.WriteString("status", result.Status.ToString());
            writer.WriteString("brewSessionId", result.BrewSessionId.ToString("D"));
            writer.WriteString("sessionStatus", result.SessionStatus);
            writer.WriteNumber("sessionConcurrencyVersion", result.SessionConcurrencyVersion);

            if (result.Usage is not null)
            {
                writer.WritePropertyName("usage");
                WriteActualIngredient(writer, result.Usage);
            }
            else
            {
                writer.WriteNull("usage");
            }

            WriteNullableGuid(writer, "voidedUsageId", result.VoidedUsageId);
            WriteNullableGuid(writer, "inventoryItemId", result.InventoryItemId);
            WriteNullableInt64(
                writer,
                "packageConcurrencyVersion",
                result.PackageConcurrencyVersion
            );
            WriteNullableDecimal(writer, "remainingPackageAmount", result.RemainingPackageAmount);
            WriteNullableDecimal(writer, "stockDeltaAmount", result.StockDeltaAmount);
            WriteNullableString(writer, "unit", result.Unit);
            WriteNullableDecimal(writer, "missingPhysicalAmount", result.MissingPhysicalAmount);
            WriteNullableDecimal(writer, "availablePhysicalAmount", result.AvailablePhysicalAmount);
            writer.WriteBoolean(
                "requiresTerminalSessionConfirmation",
                result.RequiresTerminalSessionConfirmation
            );
            writer.WriteBoolean(
                "requiresCrossPlanConfirmation",
                result.RequiresCrossPlanConfirmation
            );
            writer.WriteBoolean(
                "requiresAssociationConfirmation",
                result.RequiresAssociationConfirmation
            );
            writer.WriteBoolean(
                "requiresTargetPlanClarification",
                result.RequiresTargetPlanClarification
            );
            WriteNullableGuid(writer, "proposedAffectedPlanId", result.ProposedAffectedPlanId);

            writer.WriteStartArray("affectedPlans");
            foreach (var p in result.AffectedPlans)
            {
                writer.WriteStartObject();
                writer.WriteString("brewPlanId", p.BrewPlanId.ToString("D"));
                WriteNullableString(writer, "planName", p.PlanName);
                WriteNullableDateTimeOffset(writer, "scheduledAt", p.ScheduledAt);
                WriteNullableString(
                    writer,
                    "scheduledOn",
                    p.ScheduledOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                );
                writer.WriteString(
                    "currentReservedAmount",
                    p.CurrentReservedAmount.ToString(CultureInfo.InvariantCulture)
                );
                writer.WriteString(
                    "proposedReductionAmount",
                    p.ProposedReductionAmount.ToString(CultureInfo.InvariantCulture)
                );
                writer.WriteString(
                    "resultingDeficitAmount",
                    p.ResultingDeficitAmount.ToString(CultureInfo.InvariantCulture)
                );
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            if (result.AssociationPreview is not null)
            {
                writer.WritePropertyName("associationPreview");
                WriteAssociationPreview(writer, result.AssociationPreview);
            }
            else
            {
                writer.WriteNull("associationPreview");
            }

            writer.WriteStartArray("warnings");
            foreach (var w in result.Warnings)
            {
                writer.WriteStartObject();
                writer.WriteString("code", w.Code);
                writer.WriteString("message", w.Message);
                WriteNullableGuid(writer, "entityId", w.EntityId);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray());
    }

    public static bool TryParseOperationAudit(
        JsonDocument? document,
        Guid operationId,
        DateTimeOffset committedAt,
        bool requireAssociationPreview,
        out BrewIngredientUsageOperationResult? result
    )
    {
        result = null;
        if (document is null || document.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var root = document.RootElement;
        int schemaVersion;
        if (InventoryAuditJson.TryReadSchemaVersion(root, currentSchemaVersion))
        {
            schemaVersion = currentSchemaVersion;
        }
        else if (InventoryAuditJson.TryReadSchemaVersion(root, legacySchemaVersion))
        {
            schemaVersion = legacySchemaVersion;
        }
        else
        {
            return false;
        }

        if (
            !TryReadRequiredString(root, "status", out var statusRaw)
            || !string.Equals(
                statusRaw,
                nameof(BrewIngredientUsageOperationStatus.Committed),
                StringComparison.Ordinal
            )
            || !TryReadRequiredGuid(root, "brewSessionId", out var sessionId)
            || !TryReadRequiredString(root, "sessionStatus", out var sessionStatus)
            || !TryReadRequiredLong(root, "sessionConcurrencyVersion", out var sessionVersion)
            || !TryReadOptionalActualIngredient(root, "usage", out var usage)
            || !TryReadOptionalGuid(root, "voidedUsageId", out var voidedUsageId)
            || !TryReadOptionalGuid(root, "inventoryItemId", out var inventoryItemId)
            || !TryReadOptionalLong(root, "packageConcurrencyVersion", out var pkgVersion)
            || !TryReadOptionalDecimal(root, "remainingPackageAmount", out var remainingPkgAmount)
            || !TryReadOptionalDecimal(root, "stockDeltaAmount", out var stockDeltaAmount)
            || !TryReadOptionalString(root, "unit", out var unit)
            || !TryReadOptionalDecimal(root, "missingPhysicalAmount", out var missingPhys)
            || !TryReadOptionalDecimal(root, "availablePhysicalAmount", out var availPhys)
            || !TryReadRequiredBool(
                root,
                "requiresTerminalSessionConfirmation",
                out var reqTerminal
            )
            || !TryReadRequiredBool(root, "requiresCrossPlanConfirmation", out var reqCross)
            || !TryReadRequiredBool(root, "requiresAssociationConfirmation", out var reqAssoc)
            || !TryReadRequiredBool(root, "requiresTargetPlanClarification", out var reqClarify)
            || !TryReadOptionalGuid(root, "proposedAffectedPlanId", out var proposedPlanId)
            || !TryReadAffectedPlans(root, "affectedPlans", out var affectedPlans)
            || !TryReadAssociationPreview(
                root,
                schemaVersion,
                requireAssociationPreview,
                inventoryItemId,
                unit,
                usage,
                out var associationPreview
            )
            || !TryReadWarnings(root, "warnings", out var warnings)
        )
        {
            return false;
        }

        result = new BrewIngredientUsageOperationResult(
            BrewIngredientUsageOperationStatus.Committed,
            operationId,
            sessionId,
            sessionStatus,
            sessionVersion,
            usage,
            voidedUsageId,
            inventoryItemId,
            pkgVersion,
            remainingPkgAmount,
            stockDeltaAmount,
            unit,
            missingPhys,
            availPhys,
            reqTerminal,
            reqCross,
            reqAssoc,
            reqClarify,
            proposedPlanId,
            affectedPlans,
            associationPreview,
            warnings,
            committedAt,
            WasReplayed: true
        );
        return true;
    }

    private static void WriteAssociationPreview(
        Utf8JsonWriter writer,
        StandaloneTransactionAssociationPreview preview
    )
    {
        writer.WriteStartObject();
        writer.WriteString("inventoryTransactionId", preview.InventoryTransactionId.ToString("D"));
        writer.WriteString("inventoryItemId", preview.InventoryItemId.ToString("D"));
        writer.WriteString("packageOriginalName", preview.PackageOriginalName);
        writer.WriteString("transactionKind", preview.TransactionKind);
        writer.WriteString(
            "totalOutgoingAmount",
            preview.TotalOutgoingAmount.ToString(CultureInfo.InvariantCulture)
        );
        writer.WriteString(
            "alreadyAllocatedAmount",
            preview.AlreadyAllocatedAmount.ToString(CultureInfo.InvariantCulture)
        );
        writer.WriteString(
            "remainingAllocatableAmount",
            preview.RemainingAllocatableAmount.ToString(CultureInfo.InvariantCulture)
        );
        writer.WriteString("unit", preview.Unit);
        WriteNullableDateTimeOffset(writer, "occurredAt", preview.OccurredAt);
        writer.WriteEndObject();
    }

    private static bool TryReadAssociationPreview(
        JsonElement root,
        int schemaVersion,
        bool requireAssociationPreview,
        Guid? outerInventoryItemId,
        string? outerUnit,
        BrewSessionActualIngredient? usage,
        out StandaloneTransactionAssociationPreview? preview
    )
    {
        preview = null;
        var hasProperty = root.TryGetProperty("associationPreview", out var el);

        if (schemaVersion == legacySchemaVersion)
        {
            return !hasProperty || el.ValueKind == JsonValueKind.Null;
        }

        if (!hasProperty)
        {
            return false;
        }

        if (!requireAssociationPreview)
        {
            return el.ValueKind == JsonValueKind.Null;
        }

        if (el.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (
            !InventoryAuditJson.TryReadRequiredGuid(el, "inventoryTransactionId", out var txId)
            || !InventoryAuditJson.TryReadRequiredGuid(el, "inventoryItemId", out var itemId)
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "packageOriginalName",
                out var pkgName
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(
                el,
                "transactionKind",
                out var txKind
            )
            || !TryReadRequiredDecimal(el, "totalOutgoingAmount", out var totalOutgoing)
            || !TryReadRequiredDecimal(el, "alreadyAllocatedAmount", out var alreadyAllocated)
            || !TryReadRequiredDecimal(
                el,
                "remainingAllocatableAmount",
                out var remainingAllocatable
            )
            || !InventoryAuditJson.TryReadRequiredNonWhitespaceString(el, "unit", out var unit)
            || !TryReadOptionalDateTimeOffset(el, "occurredAt", out var occurredAt)
        )
        {
            return false;
        }

        if (
            totalOutgoing <= 0m
            || alreadyAllocated < 0m
            || alreadyAllocated > totalOutgoing
            || remainingAllocatable != totalOutgoing - alreadyAllocated
            || outerInventoryItemId != itemId
            || !string.Equals(outerUnit, unit, StringComparison.Ordinal)
            || string.Equals(txKind, "BrewUsage", StringComparison.Ordinal)
            || string.Equals(txKind, "Receipt", StringComparison.Ordinal)
            || string.Equals(txKind, "Purchase", StringComparison.Ordinal)
            || string.Equals(txKind, "Return", StringComparison.Ordinal)
            || usage is null
            || usage.Amount <= 0m
            || usage.Amount > remainingAllocatable
            || usage.InventoryItemId != itemId
            || !string.Equals(usage.Unit, unit, StringComparison.Ordinal)
            || !string.Equals(usage.OriginalName, pkgName, StringComparison.Ordinal)
            || usage.OccurredAt != occurredAt
        )
        {
            return false;
        }

        preview = new StandaloneTransactionAssociationPreview(
            txId,
            itemId,
            pkgName,
            txKind,
            totalOutgoing,
            alreadyAllocated,
            remainingAllocatable,
            unit,
            occurredAt
        );
        return true;
    }

    private static void WriteActualIngredient(
        Utf8JsonWriter writer,
        BrewSessionActualIngredient item
    )
    {
        writer.WriteStartObject();
        writer.WriteString("usageId", item.UsageId.ToString("D"));
        writer.WriteString("revisionId", item.RevisionId.ToString("D"));
        writer.WriteNumber("revisionNumber", item.RevisionNumber);
        WriteNullableGuid(writer, "planIngredientId", item.PlanIngredientId);
        WriteNullableGuid(writer, "inventoryItemId", item.InventoryItemId);
        writer.WriteString("stockMode", item.StockMode);
        writer.WriteString("originalName", item.OriginalName);
        WriteNullableGuid(writer, "canonicalAtUseId", item.CanonicalAtUseId);
        writer.WriteString("amount", item.Amount.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("unit", item.Unit);
        WriteNullableString(writer, "ingredientKind", item.IngredientKind);
        WriteNullableString(writer, "manufacturerName", item.ManufacturerName);
        WriteNullableString(writer, "countryOfOrigin", item.CountryOfOrigin);
        WriteNullableString(writer, "form", item.Form);
        WriteNullableInt(writer, "cropYear", item.CropYear);
        WriteNullableDecimal(writer, "alphaAcidPercent", item.AlphaAcidPercent);
        WriteNullableDecimal(writer, "colorEbc", item.ColorEbc);
        WriteNullableDecimal(writer, "extractPercent", item.ExtractPercent);
        WriteNullableString(writer, "extractBasis", item.ExtractBasis);
        WriteNullableDecimal(writer, "moisturePercent", item.MoisturePercent);
        WriteNullableDecimal(writer, "concentrationPercent", item.ConcentrationPercent);
        WriteNullableString(writer, "concentrationBasis", item.ConcentrationBasis);
        WriteNullableDecimal(writer, "densityGPerMl", item.DensityGPerMl);
        WriteNullableString(writer, "grainState", item.GrainState);
        WriteNullableDateTimeOffset(writer, "occurredAt", item.OccurredAt);
        writer.WriteString("revisionCreatedAt", item.RevisionCreatedAt.ToString("O"));
        WriteNullableString(writer, "notes", item.Notes);
        writer.WriteEndObject();
    }

    private static bool TryReadOptionalActualIngredient(
        JsonElement root,
        string propertyName,
        out BrewSessionActualIngredient? item
    )
    {
        item = null;
        if (!root.TryGetProperty(propertyName, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (
            !TryReadRequiredGuid(el, "usageId", out var usageId)
            || !TryReadRequiredGuid(el, "revisionId", out var revisionId)
            || !TryReadRequiredInt(el, "revisionNumber", out var revisionNumber)
            || !TryReadOptionalGuid(el, "planIngredientId", out var planIngredientId)
            || !TryReadOptionalGuid(el, "inventoryItemId", out var inventoryItemId)
            || !TryReadRequiredString(el, "stockMode", out var stockMode)
            || !TryReadRequiredString(el, "originalName", out var originalName)
            || !TryReadOptionalGuid(el, "canonicalAtUseId", out var canonicalAtUseId)
            || !TryReadRequiredDecimal(el, "amount", out var amount)
            || !TryReadRequiredString(el, "unit", out var unit)
            || !TryReadOptionalString(el, "ingredientKind", out var ingredientKind)
            || !TryReadOptionalString(el, "manufacturerName", out var manufacturerName)
            || !TryReadOptionalString(el, "countryOfOrigin", out var countryOfOrigin)
            || !TryReadOptionalString(el, "form", out var form)
            || !TryReadOptionalInt(el, "cropYear", out var cropYear)
            || !TryReadOptionalDecimal(el, "alphaAcidPercent", out var alphaAcid)
            || !TryReadOptionalDecimal(el, "colorEbc", out var colorEbc)
            || !TryReadOptionalDecimal(el, "extractPercent", out var extractPercent)
            || !TryReadOptionalString(el, "extractBasis", out var extractBasis)
            || !TryReadOptionalDecimal(el, "moisturePercent", out var moisturePercent)
            || !TryReadOptionalDecimal(el, "concentrationPercent", out var concPercent)
            || !TryReadOptionalString(el, "concentrationBasis", out var concBasis)
            || !TryReadOptionalDecimal(el, "densityGPerMl", out var density)
            || !TryReadOptionalString(el, "grainState", out var grainState)
            || !TryReadOptionalDateTimeOffset(el, "occurredAt", out var occurredAt)
            || !TryReadRequiredDateTimeOffset(el, "revisionCreatedAt", out var revCreatedAt)
            || !TryReadOptionalString(el, "notes", out var notes)
        )
        {
            return false;
        }

        item = new BrewSessionActualIngredient(
            usageId,
            revisionId,
            revisionNumber,
            planIngredientId,
            inventoryItemId,
            stockMode,
            originalName,
            canonicalAtUseId,
            amount,
            unit,
            ingredientKind,
            manufacturerName,
            countryOfOrigin,
            form,
            cropYear,
            alphaAcid,
            colorEbc,
            extractPercent,
            extractBasis,
            moisturePercent,
            concPercent,
            concBasis,
            density,
            grainState,
            occurredAt,
            revCreatedAt,
            notes
        );
        return true;
    }

    private static bool TryReadAffectedPlans(
        JsonElement root,
        string propertyName,
        out IReadOnlyList<AffectedBrewPlanImpact> plans
    )
    {
        plans = [];
        if (!root.TryGetProperty(propertyName, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<AffectedBrewPlanImpact>();
        foreach (var el in arr.EnumerateArray())
        {
            if (
                el.ValueKind != JsonValueKind.Object
                || !TryReadRequiredGuid(el, "brewPlanId", out var planId)
                || !TryReadOptionalString(el, "planName", out var planName)
                || !TryReadOptionalDateTimeOffset(el, "scheduledAt", out var scheduledAt)
                || !TryReadOptionalDateOnly(el, "scheduledOn", out var scheduledOn)
                || !TryReadRequiredDecimal(el, "currentReservedAmount", out var current)
                || !TryReadRequiredDecimal(el, "proposedReductionAmount", out var reduction)
                || !TryReadRequiredDecimal(el, "resultingDeficitAmount", out var deficit)
            )
            {
                return false;
            }

            list.Add(
                new AffectedBrewPlanImpact(
                    planId,
                    planName,
                    scheduledAt,
                    scheduledOn,
                    current,
                    reduction,
                    deficit
                )
            );
        }

        plans = list;
        return true;
    }

    private static bool TryReadWarnings(
        JsonElement root,
        string propertyName,
        out IReadOnlyList<BrewSessionUsageWarning> warnings
    )
    {
        warnings = [];
        if (!root.TryGetProperty(propertyName, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = new List<BrewSessionUsageWarning>();
        foreach (var el in arr.EnumerateArray())
        {
            if (
                el.ValueKind != JsonValueKind.Object
                || !TryReadRequiredString(el, "code", out var code)
                || !TryReadRequiredString(el, "message", out var message)
                || !TryReadOptionalGuid(el, "entityId", out var entityId)
            )
            {
                return false;
            }

            list.Add(new BrewSessionUsageWarning(code, message, entityId));
        }

        warnings = list;
        return true;
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value.ToString("D"));
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableInt(Utf8JsonWriter writer, string name, int? value)
    {
        if (value.HasValue)
        {
            writer.WriteNumber(name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableInt64(Utf8JsonWriter writer, string name, long? value)
    {
        if (value.HasValue)
        {
            writer.WriteNumber(name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableDecimal(Utf8JsonWriter writer, string name, decimal? value)
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static void WriteNullableDateTimeOffset(
        Utf8JsonWriter writer,
        string name,
        DateTimeOffset? value
    )
    {
        if (value.HasValue)
        {
            writer.WriteString(name, value.Value.ToString("O"));
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    private static bool TryReadRequiredGuid(JsonElement obj, string name, out Guid value)
    {
        value = Guid.Empty;
        return obj.TryGetProperty(name, out var el)
            && el.ValueKind == JsonValueKind.String
            && Guid.TryParse(el.GetString(), out value);
    }

    private static bool TryReadOptionalGuid(JsonElement obj, string name, out Guid? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.String || !Guid.TryParse(el.GetString(), out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredString(JsonElement obj, string name, out string value)
    {
        value = string.Empty;
        if (!obj.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var str = el.GetString();
        if (str is null)
        {
            return false;
        }

        value = str;
        return true;
    }

    private static bool TryReadOptionalString(JsonElement obj, string name, out string? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = el.GetString();
        return true;
    }

    private static bool TryReadRequiredInt(JsonElement obj, string name, out int value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt32(out value);
    }

    private static bool TryReadOptionalInt(JsonElement obj, string name, out int? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredLong(JsonElement obj, string name, out long value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var el)
            && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt64(out value);
    }

    private static bool TryReadOptionalLong(JsonElement obj, string name, out long? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt64(out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredBool(JsonElement obj, string name, out bool value)
    {
        value = false;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        if (el.ValueKind == JsonValueKind.False)
        {
            value = false;
            return true;
        }

        return false;
    }

    private static bool TryReadRequiredDecimal(JsonElement obj, string name, out decimal value)
    {
        value = 0m;
        return obj.TryGetProperty(name, out var el)
            && el.ValueKind == JsonValueKind.String
            && decimal.TryParse(
                el.GetString(),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out value
            );
    }

    private static bool TryReadOptionalDecimal(JsonElement obj, string name, out decimal? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            el.ValueKind != JsonValueKind.String
            || !decimal.TryParse(
                el.GetString(),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var parsed
            )
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadRequiredDateTimeOffset(
        JsonElement obj,
        string name,
        out DateTimeOffset value
    )
    {
        value = default;
        return obj.TryGetProperty(name, out var el)
            && el.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(
                el.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out value
            );
    }

    private static bool TryReadOptionalDateTimeOffset(
        JsonElement obj,
        string name,
        out DateTimeOffset? value
    )
    {
        value = null;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            el.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(
                el.GetString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed
            )
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryReadOptionalDateOnly(JsonElement obj, string name, out DateOnly? value)
    {
        value = null;
        if (!obj.TryGetProperty(name, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            el.ValueKind != JsonValueKind.String
            || !DateOnly.TryParseExact(
                el.GetString(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed
            )
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }
}
