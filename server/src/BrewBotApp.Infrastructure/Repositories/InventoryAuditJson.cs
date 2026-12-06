using System.Globalization;
using System.Text.Json;

namespace BrewBotApp.Infrastructure.Repositories;

internal static class InventoryAuditJson
{
    internal const decimal MaxNumeric18Scale6 = 999999999999.999999m;

    internal static readonly HashSet<string> AllowedIngredientKinds = new(StringComparer.Ordinal)
    {
        "Malt",
        "Hop",
        "Yeast",
        "WaterAddition",
        "Adjunct",
        "FiningOrProcessingAid",
        "Other",
    };

    internal static readonly HashSet<string> AllowedUnits = new(StringComparer.Ordinal)
    {
        "g",
        "ml",
        "each",
    };

    internal static readonly HashSet<string> AllowedPackageStates = new(StringComparer.Ordinal)
    {
        "Sealed",
        "Open",
        "Unknown",
    };

    internal static readonly HashSet<string> AllowedExtractBases = new(StringComparer.Ordinal)
    {
        "AsIs",
        "DryBasis",
        "Unknown",
    };

    internal static readonly HashSet<string> AllowedConcentrationBases = new(StringComparer.Ordinal)
    {
        "MassFraction",
        "VolumeFraction",
        "Unknown",
    };

    internal static readonly HashSet<string> AllowedGrainStates = new(StringComparer.Ordinal)
    {
        "Whole",
        "Milled",
    };

    internal static DateTimeOffset TruncateToUtcMicroseconds(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var truncatedTicks = utc.UtcTicks - (utc.UtcTicks % 10L);
        return new DateTimeOffset(truncatedTicks, TimeSpan.Zero);
    }

    internal static bool TryReadSchemaVersion(JsonElement root, int expectedVersion) =>
        InventoryShortfallAuditJson.TryReadSchemaVersion(root, expectedVersion);

    internal static bool TryReadRequiredGuid(JsonElement obj, string property, out Guid value)
    {
        value = Guid.Empty;
        return obj.TryGetProperty(property, out var el) && TryParseNonEmptyGuid(el, out value);
    }

    internal static bool TryReadNullableGuid(JsonElement obj, string property, out Guid? value)
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (!TryParseNonEmptyGuid(el, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    internal static bool TryReadRequiredNonWhitespaceString(
        JsonElement obj,
        string property,
        out string value
    )
    {
        value = string.Empty;
        return obj.TryGetProperty(property, out var el)
            && TryParseNonWhitespaceString(el, out value);
    }

    internal static bool TryReadNullableNonWhitespaceString(
        JsonElement obj,
        string property,
        out string? value
    )
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (!TryParseNonWhitespaceString(el, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    internal static bool TryReadRequiredEnum(
        JsonElement obj,
        string property,
        HashSet<string> allowed,
        out string value
    ) => TryReadRequiredNonWhitespaceString(obj, property, out value) && allowed.Contains(value);

    internal static bool TryReadNullableEnum(
        JsonElement obj,
        string property,
        HashSet<string> allowed,
        out string? value
    ) =>
        TryReadNullableNonWhitespaceString(obj, property, out value)
        && (value is null || allowed.Contains(value));

    internal static bool TryReadRequiredDecimal(
        JsonElement obj,
        string property,
        decimal min,
        bool strictMin,
        decimal max,
        out decimal value
    )
    {
        value = 0m;
        return obj.TryGetProperty(property, out var el)
            && TryParseBoundedDecimal(el, min, strictMin, max, out value);
    }

    internal static bool TryReadNullableDecimal(
        JsonElement obj,
        string property,
        decimal min,
        bool strictMin,
        decimal max,
        out decimal? value
    )
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (!TryParseBoundedDecimal(el, min, strictMin, max, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryParseNonEmptyGuid(JsonElement el, out Guid value)
    {
        value = Guid.Empty;
        return el.ValueKind == JsonValueKind.String
            && Guid.TryParse(el.GetString(), out value)
            && value != Guid.Empty;
    }

    private static bool TryParseNonWhitespaceString(JsonElement el, out string value)
    {
        value = string.Empty;
        if (el.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var raw = el.GetString();
        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('\0'))
        {
            return false;
        }

        value = raw;
        return true;
    }

    private static bool TryParseBoundedDecimal(
        JsonElement el,
        decimal min,
        bool strictMin,
        decimal max,
        out decimal value
    )
    {
        value = 0m;
        return el.ValueKind == JsonValueKind.Number
            && el.TryGetDecimal(out value)
            && (strictMin ? value > min : value >= min)
            && value <= max
            && decimal.Round(value, 6) == value;
    }

    internal static bool TryReadRequiredDateTimeOffset(
        JsonElement obj,
        string property,
        out DateTimeOffset value
    )
    {
        value = default;
        return obj.TryGetProperty(property, out var el)
            && el.ValueKind == JsonValueKind.String
            && el.TryGetDateTimeOffset(out value);
    }

    internal static bool TryReadNullableInt(
        JsonElement obj,
        string property,
        int minInclusive,
        out int? value
    )
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
        {
            return false;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (
            el.ValueKind != JsonValueKind.Number
            || !el.TryGetInt32(out var parsed)
            || parsed < minInclusive
        )
        {
            return false;
        }

        value = parsed;
        return true;
    }

    internal static bool TryReadNullableDateOnly(
        JsonElement obj,
        string property,
        out DateOnly? value
    )
    {
        value = null;
        if (!obj.TryGetProperty(property, out var el))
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
