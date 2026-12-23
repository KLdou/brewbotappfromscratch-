using System.Globalization;
using System.Text.Json;
using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Infrastructure.Repositories;

internal static partial class BrewActualResultAuditSnapshots
{
    private const int measurementInputV1PropertyCount = 4;
    private const int measurementInputV2PropertyCount = 13;
    private const int usageInputV1PropertyCount = 2;
    private const int usageInputV2PropertyCount = 10;

    private static void WriteMeasurementInputsV2(
        Utf8JsonWriter writer,
        IReadOnlyList<BrewActualResultMeasurementInput> measurementInputs
    )
    {
        writer.WriteNumber("measurementInputCount", measurementInputs.Count);
        writer.WritePropertyName("measurementInputs");
        writer.WriteStartArray();
        foreach (var mi in measurementInputs)
        {
            if (!mi.CorrectionId.HasValue || mi.CorrectionId.Value == Guid.Empty)
            {
                throw new ArgumentException(
                    "Normalized measurement input must carry a non-empty persisted CorrectionId.",
                    nameof(measurementInputs)
                );
            }

            var outcome = mi.CorrectionOutcome;
            writer.WriteStartObject();
            writer.WriteString("role", mi.Role);
            writer.WriteString("measurementId", mi.MeasurementId.ToString("D"));
            writer.WriteString("measurementRevisionId", mi.MeasurementRevisionId.ToString("D"));
            writer.WriteString("correctionId", mi.CorrectionId.Value.ToString("D"));
            writer.WriteString("formulaKey", outcome.FormulaKey);
            writer.WriteString("formulaVersion", outcome.FormulaVersion);
            writer.WriteString("state", outcome.State);
            WriteNullableDecimal(writer, "correctedValue", outcome.CorrectedValue);
            WriteNullableString(writer, "correctedUnit", outcome.CorrectedUnit);
            WriteNullableGuid(
                writer,
                "originalExtractRevisionId",
                outcome.OriginalExtractRevisionId
            );
            WriteNullableDecimal(writer, "originalExtractBrix", outcome.OriginalExtractBrix);
            WriteNullableString(writer, "unavailableReason", outcome.UnavailableReason);
            WriteNullableDecimal(writer, "derivedExtractBrix", outcome.DerivedExtractBrix);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteUsageInputsV2(
        Utf8JsonWriter writer,
        IReadOnlyList<BrewActualResultUsageInput> usageInputs
    )
    {
        writer.WriteNumber("usageInputCount", usageInputs.Count);
        writer.WritePropertyName("usageInputs");
        writer.WriteStartArray();
        foreach (var ui in usageInputs)
        {
            writer.WriteStartObject();
            writer.WriteString("usageId", ui.UsageId.ToString("D"));
            writer.WriteString("usageRevisionId", ui.UsageRevisionId.ToString("D"));
            WriteNullableGuid(writer, "canonicalAtCalculationId", ui.CanonicalAtCalculationId);
            WriteNullableGuid(writer, "ingredientReferenceId", ui.IngredientReferenceId);
            WriteNullableDecimal(
                writer,
                "effectiveExtractAsIsPercent",
                ui.EffectiveExtractAsIsPercent
            );
            writer.WriteString(
                "effectiveExtractAsIsPercentSource",
                ui.EffectiveExtractAsIsPercentSource
            );
            WriteNullableDecimal(writer, "effectiveAlphaAcidPercent", ui.EffectiveAlphaAcidPercent);
            writer.WriteString(
                "effectiveAlphaAcidPercentSource",
                ui.EffectiveAlphaAcidPercentSource
            );
            WriteNullableDecimal(writer, "effectiveColorEbc", ui.EffectiveColorEbc);
            writer.WriteString("effectiveColorEbcSource", ui.EffectiveColorEbcSource);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static bool TryReadMeasurementInputs(
        JsonElement obj,
        int schemaVersion,
        out IReadOnlyList<AuditMeasurementInputKey> inputs
    )
    {
        inputs = [];
        if (
            !obj.TryGetProperty("measurementInputs", out var arr)
            || arr.ValueKind != JsonValueKind.Array
        )
        {
            return false;
        }

        var expectedPropertyCount =
            schemaVersion == CurrentSchemaVersion
                ? measurementInputV2PropertyCount
                : measurementInputV1PropertyCount;
        var list = new List<AuditMeasurementInputKey>();
        var seenRoles = new HashSet<string>(StringComparer.Ordinal);
        var seenMeas = new HashSet<Guid>();
        var seenRevs = new HashSet<Guid>();

        foreach (var item in arr.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !HasExactUniquePropertyCount(item, expectedPropertyCount)
            )
            {
                return false;
            }

            if (
                !TryReadRequiredString(item, "role", out var role)
                || string.IsNullOrWhiteSpace(role)
                || !seenRoles.Add(role)
                || !TryReadRequiredGuid(item, "measurementId", out var measurementId)
                || !seenMeas.Add(measurementId)
                || !TryReadRequiredGuid(item, "measurementRevisionId", out var revId)
                || !seenRevs.Add(revId)
                || !TryReadRequiredGuid(item, "correctionId", out var corrId)
            )
            {
                return false;
            }

            if (schemaVersion == LegacySchemaVersion)
            {
                list.Add(new AuditMeasurementInputKey(role, measurementId, revId, corrId, null));
                continue;
            }

            if (
                !TryReadRequiredString(item, "formulaKey", out var formulaKey)
                || string.IsNullOrWhiteSpace(formulaKey)
                || !TryReadRequiredString(item, "formulaVersion", out var formulaVersion)
                || string.IsNullOrWhiteSpace(formulaVersion)
                || !TryReadRequiredString(item, "state", out var state)
                || !TryReadOptionalDecimal(item, "correctedValue", out var correctedValue)
                || !TryReadOptionalString(item, "correctedUnit", out var correctedUnit)
                || !TryReadOptionalGuid(
                    item,
                    "originalExtractRevisionId",
                    out var originalExtractRevisionId
                )
                || (
                    originalExtractRevisionId.HasValue
                    && originalExtractRevisionId.Value == Guid.Empty
                )
                || !TryReadOptionalDecimal(item, "originalExtractBrix", out var originalExtractBrix)
                || !TryReadOptionalString(item, "unavailableReason", out var unavailableReason)
                || !TryReadOptionalDecimal(item, "derivedExtractBrix", out var derivedExtractBrix)
                || !IsValidAuditCorrectionOutcomeState(
                    state,
                    correctedValue,
                    correctedUnit,
                    originalExtractRevisionId,
                    originalExtractBrix,
                    unavailableReason,
                    derivedExtractBrix
                )
            )
            {
                return false;
            }

            var outcome = new BrewMeasurementCorrectionOutcome(
                MeasurementRevisionId: revId,
                FormulaKey: formulaKey,
                FormulaVersion: formulaVersion,
                State: state,
                CorrectedValue: correctedValue,
                CorrectedUnit: correctedUnit,
                OriginalExtractRevisionId: originalExtractRevisionId,
                OriginalExtractBrix: originalExtractBrix,
                UnavailableReason: unavailableReason,
                DerivedExtractBrix: derivedExtractBrix
            );
            list.Add(new AuditMeasurementInputKey(role, measurementId, revId, corrId, outcome));
        }

        inputs = list;
        return true;
    }

    private static bool TryReadUsageInputs(
        JsonElement obj,
        int schemaVersion,
        out IReadOnlyList<AuditUsageInputKey> inputs
    )
    {
        inputs = [];
        if (!obj.TryGetProperty("usageInputs", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var expectedPropertyCount =
            schemaVersion == CurrentSchemaVersion
                ? usageInputV2PropertyCount
                : usageInputV1PropertyCount;
        var list = new List<AuditUsageInputKey>();
        var seenUsages = new HashSet<Guid>();
        var seenRevs = new HashSet<Guid>();

        foreach (var item in arr.EnumerateArray())
        {
            if (
                item.ValueKind != JsonValueKind.Object
                || !HasExactUniquePropertyCount(item, expectedPropertyCount)
            )
            {
                return false;
            }

            if (
                !TryReadRequiredGuid(item, "usageId", out var usageId)
                || !seenUsages.Add(usageId)
                || !TryReadRequiredGuid(item, "usageRevisionId", out var revId)
                || !seenRevs.Add(revId)
            )
            {
                return false;
            }

            if (schemaVersion == LegacySchemaVersion)
            {
                list.Add(new AuditUsageInputKey(usageId, revId, null));
                continue;
            }

            if (
                !TryReadOptionalGuid(
                    item,
                    "canonicalAtCalculationId",
                    out var canonicalAtCalculationId
                )
                || (
                    canonicalAtCalculationId.HasValue
                    && canonicalAtCalculationId.Value == Guid.Empty
                )
                || !TryReadOptionalGuid(
                    item,
                    "ingredientReferenceId",
                    out var ingredientReferenceId
                )
                || (ingredientReferenceId.HasValue && ingredientReferenceId.Value == Guid.Empty)
                || !TryReadOptionalDecimal(
                    item,
                    "effectiveExtractAsIsPercent",
                    out var effectiveExtractAsIsPercent
                )
                || !TryReadRequiredString(
                    item,
                    "effectiveExtractAsIsPercentSource",
                    out var effectiveExtractAsIsPercentSource
                )
                || string.IsNullOrWhiteSpace(effectiveExtractAsIsPercentSource)
                || !TryReadOptionalDecimal(
                    item,
                    "effectiveAlphaAcidPercent",
                    out var effectiveAlphaAcidPercent
                )
                || !TryReadRequiredString(
                    item,
                    "effectiveAlphaAcidPercentSource",
                    out var effectiveAlphaAcidPercentSource
                )
                || string.IsNullOrWhiteSpace(effectiveAlphaAcidPercentSource)
                || !TryReadOptionalDecimal(item, "effectiveColorEbc", out var effectiveColorEbc)
                || !TryReadRequiredString(
                    item,
                    "effectiveColorEbcSource",
                    out var effectiveColorEbcSource
                )
                || string.IsNullOrWhiteSpace(effectiveColorEbcSource)
            )
            {
                return false;
            }

            var values = new AuditUsageInputValues(
                CanonicalAtCalculationId: canonicalAtCalculationId,
                IngredientReferenceId: ingredientReferenceId,
                EffectiveExtractAsIsPercent: effectiveExtractAsIsPercent,
                EffectiveExtractAsIsPercentSource: effectiveExtractAsIsPercentSource,
                EffectiveAlphaAcidPercent: effectiveAlphaAcidPercent,
                EffectiveAlphaAcidPercentSource: effectiveAlphaAcidPercentSource,
                EffectiveColorEbc: effectiveColorEbc,
                EffectiveColorEbcSource: effectiveColorEbcSource
            );
            list.Add(new AuditUsageInputKey(usageId, revId, values));
        }

        inputs = list;
        return true;
    }

    private static bool IsValidAuditCorrectionOutcomeState(
        string state,
        decimal? correctedValue,
        string? correctedUnit,
        Guid? originalExtractRevisionId,
        decimal? originalExtractBrix,
        string? unavailableReason,
        decimal? derivedExtractBrix
    )
    {
        if (string.Equals(state, "Calculated", StringComparison.Ordinal))
        {
            if (
                !correctedValue.HasValue
                || string.IsNullOrWhiteSpace(correctedUnit)
                || unavailableReason is not null
            )
            {
                return false;
            }

            return IsValidAuditDerivedExtractBrix(
                correctedValue.Value,
                correctedUnit,
                originalExtractRevisionId,
                originalExtractBrix,
                derivedExtractBrix
            );
        }

        if (string.Equals(state, "Unavailable", StringComparison.Ordinal))
        {
            return !correctedValue.HasValue
                && correctedUnit is null
                && !string.IsNullOrWhiteSpace(unavailableReason)
                && !derivedExtractBrix.HasValue;
        }

        return false;
    }

    private static bool IsValidAuditDerivedExtractBrix(
        decimal correctedValue,
        string correctedUnit,
        Guid? originalExtractRevisionId,
        decimal? originalExtractBrix,
        decimal? derivedExtractBrix
    )
    {
        var hasOriginalExtractDependency =
            originalExtractRevisionId.HasValue || originalExtractBrix.HasValue;

        if (string.Equals(correctedUnit, "Brix", StringComparison.Ordinal))
        {
            var isEligible =
                !hasOriginalExtractDependency
                && IsValidDerivedExtractBrixRangeAndScale(correctedValue);
            return isEligible
                ? derivedExtractBrix.HasValue && derivedExtractBrix.Value == correctedValue
                : !derivedExtractBrix.HasValue;
        }

        if (string.Equals(correctedUnit, "SG", StringComparison.Ordinal))
        {
            if (hasOriginalExtractDependency)
            {
                return !derivedExtractBrix.HasValue;
            }

            return !derivedExtractBrix.HasValue
                || IsValidDerivedExtractBrixRangeAndScale(derivedExtractBrix.Value);
        }

        return !derivedExtractBrix.HasValue;
    }

    private static bool IsValidDerivedExtractBrixRangeAndScale(decimal value)
    {
        if (value < 0m || value > 100m)
        {
            return false;
        }

        var text = value.ToString(CultureInfo.InvariantCulture);
        var dotIndex = text.IndexOf('.', StringComparison.Ordinal);
        if (dotIndex < 0)
        {
            return true;
        }

        var trimmedFrac = text[(dotIndex + 1)..].TrimEnd('0');
        return trimmedFrac.Length <= 6;
    }

    private static bool HasExactUniquePropertyCount(JsonElement obj, int expectedCount)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in obj.EnumerateObject())
        {
            if (!seen.Add(prop.Name))
            {
                return false;
            }
        }

        return seen.Count == expectedCount;
    }
}
