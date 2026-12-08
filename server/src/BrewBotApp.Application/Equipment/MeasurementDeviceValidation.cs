using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;

namespace BrewBotApp.Application.Equipment;

/// <summary>
/// Domain validation and normalization helpers for measurement device commands and queries.
/// </summary>
public static class MeasurementDeviceValidation
{
    public const decimal MinCalibrationTemperatureC = -273.15m;
    private const int maxOffsetUnitLength = 64;
    private const int maxNotesLength = 4000;

    internal static readonly Dictionary<string, string> AllowedDeviceKinds = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Hydrometer"] = "Hydrometer",
        ["Refractometer"] = "Refractometer",
        ["PhMeter"] = "PhMeter",
        ["Thermometer"] = "Thermometer",
        ["Other"] = "Other",
    };

    public static bool TryCanonicalizeDeviceKind(
        string? raw,
        out string canonical,
        out CommandError? error
    ) =>
        EquipmentCommandValidation.TryCanonicalizeVocabulary(
            raw,
            AllowedDeviceKinds,
            "Kind",
            out canonical,
            out error
        );

    public static CommandError? ValidateOffsetPairing(decimal? rawOffset, string? offsetUnit)
    {
        if (rawOffset.HasValue && offsetUnit is null)
        {
            return new CommandError(CommandFailureKind.InvalidRequest, "OffsetUnit");
        }

        if (!rawOffset.HasValue && offsetUnit is not null)
        {
            return new CommandError(CommandFailureKind.InvalidRequest, "RawOffset");
        }

        return null;
    }

    public static bool TryNormalizeRawOffset(
        decimal? raw,
        out decimal? normalized,
        out CommandError? error
    ) =>
        TryNormalizeBoundedDecimal(
            raw,
            -EquipmentCommandValidation.MaxNumeric18Scale6,
            EquipmentCommandValidation.MaxNumeric18Scale6,
            minInclusive: true,
            "RawOffset",
            out normalized,
            out error
        );

    public static bool TryNormalizeOffsetUnit(
        string? raw,
        out string? normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (
            !EquipmentCommandValidation.TryNormalizeRequiredText(
                raw,
                "OffsetUnit",
                maxOffsetUnitLength,
                out var trimmed,
                out error
            )
        )
        {
            normalized = null;
            return false;
        }

        normalized = trimmed;
        return true;
    }

    public static bool TryNormalizeCalibrationTemperatureC(
        decimal? raw,
        out decimal? normalized,
        out CommandError? error
    ) =>
        TryNormalizeBoundedDecimal(
            raw,
            MinCalibrationTemperatureC,
            EquipmentCommandValidation.MaxNumeric18Scale6,
            minInclusive: true,
            "CalibrationTemperatureC",
            out normalized,
            out error
        );

    public static bool TryNormalizeWortCorrectionFactor(
        decimal? raw,
        out decimal? normalized,
        out CommandError? error
    ) =>
        TryNormalizeBoundedDecimal(
            raw,
            0m,
            EquipmentCommandValidation.MaxNumeric18Scale6,
            minInclusive: false,
            "WortCorrectionFactor",
            out normalized,
            out error
        );

    public static bool TryNormalizeEquipmentNotes(
        string? raw,
        out string? normalized,
        out CommandError? error
    ) =>
        EquipmentCommandValidation.TryNormalizeOptionalText(
            raw,
            "EquipmentNotes",
            maxNotesLength,
            out normalized,
            out error
        );

    public static bool TryNormalizeDeviceKindPatch(
        EquipmentFieldPatch<string> patch,
        out EquipmentFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = EquipmentFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (!TryCanonicalizeDeviceKind(patch.Value, out var canonical, out error))
        {
            normalized = EquipmentFieldPatch<string>.Unchanged;
            return false;
        }

        normalized = EquipmentFieldPatch<string>.Set(canonical);
        return true;
    }

    public static bool TryNormalizeRawOffsetPatch(
        EquipmentFieldPatch<decimal?> patch,
        out EquipmentFieldPatch<decimal?> normalized,
        out CommandError? error
    ) => TryNormalizeDecimalPatch(patch, TryNormalizeRawOffset, out normalized, out error);

    public static bool TryNormalizeOffsetUnitPatch(
        EquipmentFieldPatch<string> patch,
        out EquipmentFieldPatch<string> normalized,
        out CommandError? error
    ) =>
        EquipmentCommandValidation.TryNormalizeClearableTextPatch(
            patch,
            "OffsetUnit",
            maxOffsetUnitLength,
            out normalized,
            out error
        );

    public static bool TryNormalizeCalibrationTemperatureCPatch(
        EquipmentFieldPatch<decimal?> patch,
        out EquipmentFieldPatch<decimal?> normalized,
        out CommandError? error
    ) =>
        TryNormalizeDecimalPatch(
            patch,
            TryNormalizeCalibrationTemperatureC,
            out normalized,
            out error
        );

    public static bool TryNormalizeWortCorrectionFactorPatch(
        EquipmentFieldPatch<decimal?> patch,
        out EquipmentFieldPatch<decimal?> normalized,
        out CommandError? error
    ) =>
        TryNormalizeDecimalPatch(
            patch,
            TryNormalizeWortCorrectionFactor,
            out normalized,
            out error
        );

    private delegate bool DecimalNormalizer(
        decimal? raw,
        out decimal? normalized,
        out CommandError? error
    );

    private static bool TryNormalizeDecimalPatch(
        EquipmentFieldPatch<decimal?> patch,
        DecimalNormalizer normalizer,
        out EquipmentFieldPatch<decimal?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = EquipmentFieldPatch<decimal?>.Unchanged;
            error = null;
            return true;
        }

        if (!patch.Value.HasValue)
        {
            normalized = EquipmentFieldPatch<decimal?>.Clear;
            error = null;
            return true;
        }

        if (!normalizer(patch.Value, out var rounded, out error))
        {
            normalized = EquipmentFieldPatch<decimal?>.Unchanged;
            return false;
        }

        normalized = EquipmentFieldPatch<decimal?>.Set(rounded);
        return true;
    }

    private static bool TryNormalizeBoundedDecimal(
        decimal? raw,
        decimal min,
        decimal max,
        bool minInclusive,
        string fieldName,
        out decimal? normalized,
        out CommandError? error
    )
    {
        if (!raw.HasValue)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (!IsWithinBounds(raw.Value, min, max, minInclusive))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw.Value, 6, MidpointRounding.AwayFromZero);
        if (!IsWithinBounds(rounded, min, max, minInclusive))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = rounded;
        error = null;
        return true;
    }

    private static bool IsWithinBounds(
        decimal value,
        decimal min,
        decimal max,
        bool minInclusive
    ) => (minInclusive ? value >= min : value > min) && value <= max;
}
