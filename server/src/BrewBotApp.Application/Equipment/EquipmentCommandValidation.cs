using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Equipment.Models.Commands;

namespace BrewBotApp.Application.Equipment;

internal static class EquipmentCommandValidation
{
    internal const decimal MaxNumeric18Scale6 = 999999999999.999999m;
    private const int maxIdempotencyKeyBytes = 256;
    private const int maxNameLength = 200;
    private const int maxStatusNoteLength = 1000;
    private const int maxNotesLength = 4000;
    private const int maxReasonLength = 500;
    private const int maxPowerLevels = 50;

    internal static readonly Dictionary<string, string> AllowedKinds = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Kettle"] = "Kettle",
        ["Fermenter"] = "Fermenter",
        ["Mill"] = "Mill",
        ["Chiller"] = "Chiller",
        ["TemperatureController"] = "TemperatureController",
        ["MeasuringDevice"] = "MeasuringDevice",
        ["Other"] = "Other",
    };

    internal static readonly Dictionary<string, string> AllowedOperationalStatuses = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Unknown"] = "Unknown",
        ["Serviceable"] = "Serviceable",
        ["Faulty"] = "Faulty",
        ["Maintenance"] = "Maintenance",
    };

    public static bool TryValidateIdempotencyKey(
        string? rawKey,
        out string normalizedKey,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            normalizedKey = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        var trimmed = rawKey.Trim();
        if (
            trimmed.Contains('\0', StringComparison.Ordinal)
            || Encoding.UTF8.GetByteCount(trimmed) > maxIdempotencyKeyBytes
        )
        {
            normalizedKey = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        normalizedKey = trimmed;
        error = null;
        return true;
    }

    public static bool TryCanonicalizeVocabulary(
        string? raw,
        Dictionary<string, string> allowed,
        string fieldName,
        out string canonical,
        out CommandError? error
    )
    {
        if (
            string.IsNullOrWhiteSpace(raw)
            || raw.Contains('\0', StringComparison.Ordinal)
            || !allowed.TryGetValue(raw.Trim(), out var matched)
        )
        {
            canonical = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        canonical = matched;
        error = null;
        return true;
    }

    public static bool TryNormalizeRequiredText(
        string? raw,
        string fieldName,
        int maxLength,
        out string normalized,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('\0', StringComparison.Ordinal))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > maxLength)
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public static bool TryNormalizeOptionalText(
        string? raw,
        string fieldName,
        int maxLength,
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

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (trimmed.Length > maxLength)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public static bool TryNormalizeName(
        string? raw,
        out string normalized,
        out CommandError? error
    ) => TryNormalizeRequiredText(raw, "Name", maxNameLength, out normalized, out error);

    public static bool TryNormalizeStatusNote(
        string? raw,
        out string? normalized,
        out CommandError? error
    ) =>
        TryNormalizeOptionalText(raw, "StatusNote", maxStatusNoteLength, out normalized, out error);

    public static bool TryNormalizeNotes(
        string? raw,
        out string? normalized,
        out CommandError? error
    ) => TryNormalizeOptionalText(raw, "Notes", maxNotesLength, out normalized, out error);

    public static bool TryNormalizeReason(
        string? raw,
        out string? normalized,
        out CommandError? error
    ) => TryNormalizeOptionalText(raw, "Reason", maxReasonLength, out normalized, out error);

    public static bool TryNormalizeNamePatch(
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

        if (!TryNormalizeName(patch.Value, out var text, out error))
        {
            normalized = EquipmentFieldPatch<string>.Unchanged;
            return false;
        }

        normalized = EquipmentFieldPatch<string>.Set(text);
        return true;
    }

    public static bool TryNormalizeOperationalStatusPatch(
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

        if (
            !TryCanonicalizeVocabulary(
                patch.Value,
                AllowedOperationalStatuses,
                "OperationalStatus",
                out var canonical,
                out error
            )
        )
        {
            normalized = EquipmentFieldPatch<string>.Unchanged;
            return false;
        }

        normalized = EquipmentFieldPatch<string>.Set(canonical);
        return true;
    }

    public static bool TryNormalizeClearableTextPatch(
        EquipmentFieldPatch<string> patch,
        string fieldName,
        int maxLength,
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

        if (patch.Value is null)
        {
            normalized = EquipmentFieldPatch<string>.Clear;
            error = null;
            return true;
        }

        if (
            !TryNormalizeRequiredText(patch.Value, fieldName, maxLength, out var trimmed, out error)
        )
        {
            normalized = EquipmentFieldPatch<string>.Unchanged;
            return false;
        }

        normalized = EquipmentFieldPatch<string>.Set(trimmed);
        return true;
    }

    public static bool TryNormalizeStatusNotePatch(
        EquipmentFieldPatch<string> patch,
        out EquipmentFieldPatch<string> normalized,
        out CommandError? error
    ) =>
        TryNormalizeClearableTextPatch(
            patch,
            "StatusNote",
            maxStatusNoteLength,
            out normalized,
            out error
        );

    public static bool TryNormalizeNotesPatch(
        EquipmentFieldPatch<string> patch,
        out EquipmentFieldPatch<string> normalized,
        out CommandError? error
    ) => TryNormalizeClearableTextPatch(patch, "Notes", maxNotesLength, out normalized, out error);

    public static bool TryNormalizeNonNegativeDecimal(
        decimal? raw,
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

        if (raw.Value < 0m || raw.Value > MaxNumeric18Scale6)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw.Value, 6, MidpointRounding.AwayFromZero);
        if (rounded < 0m || rounded > MaxNumeric18Scale6)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = rounded;
        error = null;
        return true;
    }

    public static bool TryNormalizeDecimalPatch(
        EquipmentFieldPatch<decimal?> patch,
        string fieldName,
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

        if (!TryNormalizeNonNegativeDecimal(patch.Value, fieldName, out var rounded, out error))
        {
            normalized = EquipmentFieldPatch<decimal?>.Unchanged;
            return false;
        }

        normalized = EquipmentFieldPatch<decimal?>.Set(rounded);
        return true;
    }

    public static bool TryNormalizePowerWatts(
        IReadOnlyList<int>? rawPowers,
        bool required,
        out IReadOnlyList<int> normalized,
        out CommandError? error
    )
    {
        if (rawPowers is null)
        {
            if (required)
            {
                normalized = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, "PowerWatts");
                return false;
            }

            normalized = [];
            error = null;
            return true;
        }

        if (rawPowers.Count > maxPowerLevels)
        {
            normalized = [];
            error = new CommandError(CommandFailureKind.InvalidRequest, "PowerWatts");
            return false;
        }

        var seen = new HashSet<int>();
        var list = new List<int>(rawPowers.Count);
        foreach (var watts in rawPowers)
        {
            if (watts < 1 || !seen.Add(watts))
            {
                normalized = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, "PowerWatts");
                return false;
            }

            list.Add(watts);
        }

        list.Sort();
        normalized = list;
        error = null;
        return true;
    }
}
