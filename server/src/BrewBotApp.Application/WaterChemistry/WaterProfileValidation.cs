using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.WaterChemistry.Models.Commands;

namespace BrewBotApp.Application.WaterChemistry;

internal static class WaterProfileValidation
{
    internal const decimal MaxIonPpm = 50000m;
    internal const decimal MaxPh = 14m;
    internal const int MaxSearchTextLength = 200;

    private const int maxIdempotencyKeyBytes = 256;
    private const int maxNameLength = 200;
    private const int maxNotesLength = 4000;
    private const int maxReasonLength = 500;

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

    public static bool TryNormalizeName(
        string? raw,
        out string normalized,
        out CommandError? error
    ) => TryNormalizeRequiredText(raw, "Name", maxNameLength, out normalized, out error);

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

    public static bool TryNormalizeIonPpm(
        decimal? raw,
        string fieldName,
        out decimal? normalized,
        out CommandError? error
    ) => TryNormalizeBoundedDecimal(raw, 0m, MaxIonPpm, fieldName, out normalized, out error);

    public static bool TryNormalizePh(
        decimal? raw,
        out decimal? normalized,
        out CommandError? error
    ) => TryNormalizeBoundedDecimal(raw, 0m, MaxPh, "Ph", out normalized, out error);

    public static bool TryNormalizeSourceDocumentVersionId(
        Guid? raw,
        out Guid? normalized,
        out CommandError? error
    )
    {
        if (!raw.HasValue)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Value == Guid.Empty)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, "SourceDocumentVersionId");
            return false;
        }

        normalized = raw.Value;
        error = null;
        return true;
    }

    public static bool TryNormalizeNamePatch(
        WaterProfileFieldPatch<string> patch,
        out WaterProfileFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = WaterProfileFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (!TryNormalizeName(patch.Value, out var trimmed, out error))
        {
            normalized = WaterProfileFieldPatch<string>.Unchanged;
            return false;
        }

        normalized = WaterProfileFieldPatch<string>.Set(trimmed);
        error = null;
        return true;
    }

    public static bool TryNormalizeIonPatch(
        WaterProfileFieldPatch<decimal?> patch,
        string fieldName,
        out WaterProfileFieldPatch<decimal?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = WaterProfileFieldPatch<decimal?>.Unchanged;
            error = null;
            return true;
        }

        if (!patch.Value.HasValue)
        {
            normalized = WaterProfileFieldPatch<decimal?>.Clear;
            error = null;
            return true;
        }

        if (!TryNormalizeIonPpm(patch.Value, fieldName, out var rounded, out error))
        {
            normalized = WaterProfileFieldPatch<decimal?>.Unchanged;
            return false;
        }

        normalized = WaterProfileFieldPatch<decimal?>.Set(rounded);
        return true;
    }

    public static bool TryNormalizePhPatch(
        WaterProfileFieldPatch<decimal?> patch,
        out WaterProfileFieldPatch<decimal?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = WaterProfileFieldPatch<decimal?>.Unchanged;
            error = null;
            return true;
        }

        if (!patch.Value.HasValue)
        {
            normalized = WaterProfileFieldPatch<decimal?>.Clear;
            error = null;
            return true;
        }

        if (!TryNormalizePh(patch.Value, out var rounded, out error))
        {
            normalized = WaterProfileFieldPatch<decimal?>.Unchanged;
            return false;
        }

        normalized = WaterProfileFieldPatch<decimal?>.Set(rounded);
        return true;
    }

    public static bool TryNormalizeSourceDocumentVersionIdPatch(
        WaterProfileFieldPatch<Guid?> patch,
        out WaterProfileFieldPatch<Guid?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = WaterProfileFieldPatch<Guid?>.Unchanged;
            error = null;
            return true;
        }

        if (!patch.Value.HasValue)
        {
            normalized = WaterProfileFieldPatch<Guid?>.Clear;
            error = null;
            return true;
        }

        if (patch.Value.Value == Guid.Empty)
        {
            normalized = WaterProfileFieldPatch<Guid?>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "SourceDocumentVersionId");
            return false;
        }

        normalized = WaterProfileFieldPatch<Guid?>.Set(patch.Value.Value);
        error = null;
        return true;
    }

    public static bool TryNormalizeNotesPatch(
        WaterProfileFieldPatch<string> patch,
        out WaterProfileFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = WaterProfileFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = WaterProfileFieldPatch<string>.Clear;
            error = null;
            return true;
        }

        if (
            !TryNormalizeRequiredText(
                patch.Value,
                "Notes",
                maxNotesLength,
                out var trimmed,
                out error
            )
        )
        {
            normalized = WaterProfileFieldPatch<string>.Unchanged;
            return false;
        }

        normalized = WaterProfileFieldPatch<string>.Set(trimmed);
        error = null;
        return true;
    }

    private static bool TryNormalizeRequiredText(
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

    private static bool TryNormalizeOptionalText(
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

    private static bool TryNormalizeBoundedDecimal(
        decimal? raw,
        decimal minInclusive,
        decimal maxInclusive,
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

        if (raw.Value < minInclusive || raw.Value > maxInclusive)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw.Value, 6, MidpointRounding.AwayFromZero);
        if (rounded < minInclusive || rounded > maxInclusive)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = rounded;
        error = null;
        return true;
    }
}
