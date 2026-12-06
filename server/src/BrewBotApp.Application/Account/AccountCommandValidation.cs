using System.Text;
using System.Text.RegularExpressions;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Account;

internal static partial class AccountCommandValidation
{
    private const int maxIdempotencyKeyBytes = 256;
    private const int maxDisplayNameLength = 200;
    private const int maxTimeZoneLength = 100;
    private const int maxLanguageLength = 16;
    private const int minRepeatSeconds = 1;
    private const int maxRepeatSeconds = 86400;

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$", RegexOptions.CultureInvariant)]
    private static partial Regex LanguageTagRegex();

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

    public static bool TryNormalizeDisplayNamePatch(
        AccountFieldPatch<string> patch,
        out AccountFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = AccountFieldPatch<string>.Clear;
            error = null;
            return true;
        }

        if (
            string.IsNullOrWhiteSpace(patch.Value)
            || patch.Value.Contains('\0', StringComparison.Ordinal)
        )
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "DisplayName");
            return false;
        }

        var trimmed = patch.Value.Trim();
        if (trimmed.Length > maxDisplayNameLength)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "DisplayName");
            return false;
        }

        normalized = AccountFieldPatch<string>.Set(trimmed);
        error = null;
        return true;
    }

    public static bool TryNormalizeTimeZonePatch(
        AccountFieldPatch<string> patch,
        out AccountFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (
            string.IsNullOrWhiteSpace(patch.Value)
            || patch.Value.Contains('\0', StringComparison.Ordinal)
        )
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "TimeZone");
            return false;
        }

        var trimmed = patch.Value.Trim();
        if (trimmed.Length > maxTimeZoneLength)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "TimeZone");
            return false;
        }

        if (string.Equals(trimmed, "UTC", StringComparison.OrdinalIgnoreCase))
        {
            normalized = AccountFieldPatch<string>.Set("UTC");
            error = null;
            return true;
        }

        if (!TimeZoneInfo.TryConvertIanaIdToWindowsId(trimmed, out _))
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "TimeZone");
            return false;
        }

        normalized = AccountFieldPatch<string>.Set(trimmed);
        error = null;
        return true;
    }

    public static bool TryNormalizeLanguagePatch(
        AccountFieldPatch<string> patch,
        out AccountFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (
            string.IsNullOrWhiteSpace(patch.Value)
            || patch.Value.Contains('\0', StringComparison.Ordinal)
        )
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Language");
            return false;
        }

        var trimmed = patch.Value.Trim();
        if (trimmed.Length > maxLanguageLength || !LanguageTagRegex().IsMatch(trimmed))
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Language");
            return false;
        }

        var parts = trimmed.Split('-');
        parts[0] = parts[0].ToLowerInvariant();
        for (var i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 2 && part.All(char.IsAsciiLetter))
            {
                parts[i] = part.ToUpperInvariant();
            }
            else if (part.Length == 4 && part.All(char.IsAsciiLetter))
            {
                parts[i] = string.Concat(
                    char.ToUpperInvariant(part[0]),
                    part[1..].ToLowerInvariant()
                );
            }
            else
            {
                parts[i] = part.ToLowerInvariant();
            }
        }

        normalized = AccountFieldPatch<string>.Set(string.Join('-', parts));
        error = null;
        return true;
    }

    public static bool TryNormalizeUnitSystemPatch(
        AccountFieldPatch<string> patch,
        out AccountFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (string.Equals(patch.Value?.Trim(), "Metric", StringComparison.OrdinalIgnoreCase))
        {
            normalized = AccountFieldPatch<string>.Set("Metric");
            error = null;
            return true;
        }

        if (string.Equals(patch.Value?.Trim(), "Imperial", StringComparison.OrdinalIgnoreCase))
        {
            normalized = AccountFieldPatch<string>.Set("Imperial");
            error = null;
            return true;
        }

        normalized = AccountFieldPatch<string>.Unchanged;
        error = new CommandError(CommandFailureKind.InvalidRequest, "UnitSystem");
        return false;
    }

    public static bool TryNormalizeDensityUnitPatch(
        AccountFieldPatch<string> patch,
        out AccountFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (string.Equals(patch.Value?.Trim(), "Brix", StringComparison.OrdinalIgnoreCase))
        {
            normalized = AccountFieldPatch<string>.Set("Brix");
            error = null;
            return true;
        }

        if (string.Equals(patch.Value?.Trim(), "SG", StringComparison.OrdinalIgnoreCase))
        {
            normalized = AccountFieldPatch<string>.Set("SG");
            error = null;
            return true;
        }

        normalized = AccountFieldPatch<string>.Unchanged;
        error = new CommandError(CommandFailureKind.InvalidRequest, "DensityUnit");
        return false;
    }

    public static bool TryNormalizeDensityMethodPatch(
        AccountFieldPatch<string> patch,
        out AccountFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = AccountFieldPatch<string>.Clear;
            error = null;
            return true;
        }

        if (string.Equals(patch.Value.Trim(), "Hydrometer", StringComparison.OrdinalIgnoreCase))
        {
            normalized = AccountFieldPatch<string>.Set("Hydrometer");
            error = null;
            return true;
        }

        if (string.Equals(patch.Value.Trim(), "Refractometer", StringComparison.OrdinalIgnoreCase))
        {
            normalized = AccountFieldPatch<string>.Set("Refractometer");
            error = null;
            return true;
        }

        normalized = AccountFieldPatch<string>.Unchanged;
        error = new CommandError(CommandFailureKind.InvalidRequest, "DensityMethod");
        return false;
    }

    public static bool TryNormalizeDeviceIdPatch(
        AccountFieldPatch<Guid?> patch,
        out AccountFieldPatch<Guid?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<Guid?>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = AccountFieldPatch<Guid?>.Clear;
            error = null;
            return true;
        }

        if (patch.Value.Value == Guid.Empty)
        {
            normalized = AccountFieldPatch<Guid?>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "DefaultDensityDeviceId");
            return false;
        }

        normalized = AccountFieldPatch<Guid?>.Set(patch.Value.Value);
        error = null;
        return true;
    }

    public static bool TryNormalizeRemindersEnabledPatch(
        AccountFieldPatch<bool?> patch,
        out AccountFieldPatch<bool?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<bool?>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = AccountFieldPatch<bool?>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "RemindersEnabled");
            return false;
        }

        normalized = AccountFieldPatch<bool?>.Set(patch.Value.Value);
        error = null;
        return true;
    }

    public static bool TryNormalizeRepeatSecondsPatch(
        AccountFieldPatch<int?> patch,
        out AccountFieldPatch<int?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = AccountFieldPatch<int?>.Unchanged;
            error = null;
            return true;
        }

        if (
            patch.Value is null
            || patch.Value.Value < minRepeatSeconds
            || patch.Value.Value > maxRepeatSeconds
        )
        {
            normalized = AccountFieldPatch<int?>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, "RepeatSeconds");
            return false;
        }

        normalized = AccountFieldPatch<int?>.Set(patch.Value.Value);
        error = null;
        return true;
    }
}
