using System.Globalization;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public static class BrewMeasurementWriteValidation
{
    private const int maxTimeZoneLength = 100;
    private const decimal minTemperatureC = -273.15m;
    private const decimal minTemperatureF = -459.67m;

    private static readonly Dictionary<string, string> allowedKinds = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Density"] = "Density",
        ["PH"] = "PH",
        ["Temperature"] = "Temperature",
        ["Volume"] = "Volume",
    };

    private static readonly Dictionary<string, string> allowedStages = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Mash"] = "Mash",
        ["PreBoil"] = "PreBoil",
        ["Boil"] = "Boil",
        ["PostBoil"] = "PostBoil",
        ["IntoFermenter"] = "IntoFermenter",
        ["Fermentation"] = "Fermentation",
        ["Packaging"] = "Packaging",
        ["Other"] = "Other",
        ["Unknown"] = "Unknown",
    };

    private static readonly Dictionary<string, string> allowedContexts = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["BeforeAlcohol"] = "BeforeAlcohol",
        ["AlcoholPresent"] = "AlcoholPresent",
        ["Unknown"] = "Unknown",
    };

    private static readonly Dictionary<string, Dictionary<string, string>> allowedUnitsByKind = new(
        StringComparer.Ordinal
    )
    {
        ["Density"] = new(StringComparer.OrdinalIgnoreCase) { ["SG"] = "SG", ["Brix"] = "Brix" },
        ["PH"] = new(StringComparer.OrdinalIgnoreCase) { ["pH"] = "pH" },
        ["Temperature"] = new(StringComparer.OrdinalIgnoreCase) { ["C"] = "C", ["F"] = "F" },
        ["Volume"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ml"] = "ml",
            ["L"] = "L",
            ["US_fl_oz"] = "US_fl_oz",
            ["US_qt"] = "US_qt",
            ["US_gal"] = "US_gal",
        },
    };

    private static readonly Dictionary<string, Dictionary<string, string>> allowedMethodsByKind =
        new(StringComparer.Ordinal)
        {
            ["Density"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Hydrometer"] = "Hydrometer",
                ["Refractometer"] = "Refractometer",
            },
            ["PH"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["PhMeter"] = "PhMeter",
                ["Other"] = "Other",
                ["Unknown"] = "Unknown",
            },
            ["Temperature"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Thermometer"] = "Thermometer",
                ["Other"] = "Other",
                ["Unknown"] = "Unknown",
            },
            ["Volume"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Volumetric"] = "Volumetric",
                ["Other"] = "Other",
                ["Unknown"] = "Unknown",
            },
        };

    public static bool TryValidateRecord(
        RecordBrewMeasurementCommand? command,
        out RecordBrewMeasurementCommand? normalized,
        out CommandError? error
    )
    {
        normalized = null;
        if (command is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "command");
            return false;
        }

        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out error
            )
        )
        {
            return false;
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "BrewSessionId");
            return false;
        }

        if (command.ExpectedSessionConcurrencyVersion < 1)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedSessionConcurrencyVersion"
            );
            return false;
        }

        if (
            !TryNormalizeObservation(
                command.Observation,
                isRevision: false,
                out var normalizedObservation,
                out error
            )
        )
        {
            return false;
        }

        normalized = new RecordBrewMeasurementCommand(
            normalizedKey,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            normalizedObservation!
        );
        error = null;
        return true;
    }

    public static bool TryValidateRevise(
        ReviseBrewMeasurementCommand? command,
        out ReviseBrewMeasurementCommand? normalized,
        out CommandError? error
    )
    {
        normalized = null;
        if (command is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "command");
            return false;
        }

        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out error
            )
        )
        {
            return false;
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "BrewSessionId");
            return false;
        }

        if (command.ExpectedSessionConcurrencyVersion < 1)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedSessionConcurrencyVersion"
            );
            return false;
        }

        if (command.MeasurementId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "MeasurementId");
            return false;
        }

        if (command.ExpectedCurrentRevisionId == Guid.Empty)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedCurrentRevisionId"
            );
            return false;
        }

        string? normalizedPreviewHash = null;
        if (command.ConfirmedPreviewHash is not null)
        {
            if (
                string.IsNullOrWhiteSpace(command.ConfirmedPreviewHash)
                || command.ConfirmedPreviewHash.Contains('\0', StringComparison.Ordinal)
            )
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ConfirmedPreviewHash");
                return false;
            }

            var trimmedHash = command.ConfirmedPreviewHash.Trim();
            if (!IsLowerHex64(trimmedHash))
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ConfirmedPreviewHash");
                return false;
            }

            normalizedPreviewHash = trimmedHash;
        }

        if (command.Observation is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Observation");
            return false;
        }

        var asInput = new BrewObservationInput(
            command.Observation.Kind,
            command.Observation.RawValue,
            command.Observation.ObservedOn,
            command.Observation.RawUnit,
            command.Observation.Method,
            command.Observation.DeviceId,
            command.Observation.ObservedTimeZone,
            command.Observation.ObservedAt,
            command.Observation.Stage,
            command.Observation.StepId,
            command.Observation.FermentationContext,
            command.Observation.TemperatureC,
            command.Observation.Notes
        );

        if (
            !TryNormalizeObservation(
                asInput,
                isRevision: true,
                out var normalizedObservation,
                out error
            )
        )
        {
            return false;
        }

        var normalizedReplacement = new BrewObservationReplacement(
            normalizedObservation!.Kind,
            normalizedObservation.RawValue,
            normalizedObservation.ObservedOn,
            normalizedObservation.RawUnit!,
            normalizedObservation.Method!,
            normalizedObservation.DeviceId,
            normalizedObservation.ObservedTimeZone!,
            normalizedObservation.ObservedAt,
            normalizedObservation.Stage,
            normalizedObservation.StepId,
            normalizedObservation.FermentationContext,
            normalizedObservation.TemperatureC,
            normalizedObservation.Notes
        );

        normalized = new ReviseBrewMeasurementCommand(
            normalizedKey,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            command.MeasurementId,
            command.ExpectedCurrentRevisionId,
            normalizedReplacement,
            normalizedPreviewHash
        );
        error = null;
        return true;
    }

    public static bool TryValidateRawValueForUnit(
        string kind,
        string rawUnit,
        decimal rawValue,
        out CommandError? error
    )
    {
        if (!FitsPostgresNumeric(rawValue, precision: 28, scale: 12))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "RawValue");
            return false;
        }

        var valid = (kind, rawUnit) switch
        {
            ("Density", "SG") => rawValue > 0m,
            ("Density", "Brix") => true,
            ("PH", "pH") => rawValue >= 0m && rawValue <= 14m,
            ("Temperature", "C") => rawValue >= minTemperatureC,
            ("Temperature", "F") => rawValue >= minTemperatureF,
            ("Volume", "ml" or "L" or "US_fl_oz" or "US_qt" or "US_gal") => rawValue >= 0m,
            _ => false,
        };

        if (!valid)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "RawValue");
            return false;
        }

        error = null;
        return true;
    }

    public static bool TryValidateObservedAtCalendarDate(
        DateTimeOffset observedAtUtc,
        DateOnly observedOn,
        string ianaTimeZone,
        out CommandError? error
    )
    {
        if (!TryResolveIanaTimeZone(ianaTimeZone, out _, out var tzInfo) || tzInfo is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedTimeZone");
            return false;
        }

        var localDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(observedAtUtc.ToUniversalTime(), tzInfo).DateTime
        );
        if (localDate != observedOn)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedOn");
            return false;
        }

        error = null;
        return true;
    }

    public static bool TryResolveIanaTimeZone(
        string? raw,
        out string normalizedId,
        out TimeZoneInfo? timeZoneInfo
    )
    {
        normalizedId = string.Empty;
        timeZoneInfo = null;

        if (string.IsNullOrWhiteSpace(raw) || raw.Contains('\0', StringComparison.Ordinal))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > maxTimeZoneLength)
        {
            return false;
        }

        if (string.Equals(trimmed, "UTC", StringComparison.OrdinalIgnoreCase))
        {
            normalizedId = "UTC";
            timeZoneInfo = TimeZoneInfo.Utc;
            return true;
        }

        if (
            !TimeZoneInfo.TryConvertIanaIdToWindowsId(trimmed, out _)
            || !TimeZoneInfo.TryFindSystemTimeZoneById(trimmed, out var resolved)
        )
        {
            return false;
        }

        normalizedId = trimmed;
        timeZoneInfo = resolved;
        return true;
    }

    private static bool TryNormalizeObservation(
        BrewObservationInput? obs,
        bool isRevision,
        out BrewObservationInput? normalized,
        out CommandError? error
    )
    {
        normalized = null;
        if (obs is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Observation");
            return false;
        }

        if (!TryNormalizeDictionary(obs.Kind, allowedKinds, "Kind", out var kind, out error))
        {
            return false;
        }

        if (!FitsPostgresNumeric(obs.RawValue, precision: 28, scale: 12))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "RawValue");
            return false;
        }

        var normalizedRawValue = obs.RawValue == 0m ? 0m : obs.RawValue;

        string? normalizedUnit = null;
        var unitRequired = isRevision || !string.Equals(kind, "Density", StringComparison.Ordinal);
        if (obs.RawUnit is null)
        {
            if (unitRequired)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "RawUnit");
                return false;
            }
        }
        else if (
            !TryNormalizeDictionary(
                obs.RawUnit,
                allowedUnitsByKind[kind],
                "RawUnit",
                out normalizedUnit,
                out error
            )
        )
        {
            return false;
        }

        if (
            normalizedUnit is not null
            && !TryValidateRawValueForUnit(kind, normalizedUnit, normalizedRawValue, out error)
        )
        {
            return false;
        }

        if (obs.DeviceId.HasValue && obs.DeviceId.Value == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "DeviceId");
            return false;
        }

        string? normalizedMethod = null;
        if (obs.Method is null)
        {
            if (isRevision)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "Method");
                return false;
            }
        }
        else if (
            !TryNormalizeDictionary(
                obs.Method,
                allowedMethodsByKind[kind],
                "Method",
                out normalizedMethod,
                out error
            )
        )
        {
            return false;
        }

        if (
            obs.DeviceId.HasValue
            && string.Equals(normalizedMethod, "Unknown", StringComparison.Ordinal)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Method");
            return false;
        }

        if (obs.ObservedOn == default)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedOn");
            return false;
        }

        string? normalizedTimeZone = null;
        TimeZoneInfo? resolvedTzInfo = null;
        if (obs.ObservedTimeZone is null)
        {
            if (isRevision)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedTimeZone");
                return false;
            }
        }
        else if (
            !TryResolveIanaTimeZone(
                obs.ObservedTimeZone,
                out normalizedTimeZone,
                out resolvedTzInfo
            )
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedTimeZone");
            return false;
        }

        DateTimeOffset? normalizedObservedAt = null;
        if (obs.ObservedAt.HasValue)
        {
            var rawAt = obs.ObservedAt.Value;
            if (rawAt == default)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedAt");
                return false;
            }

            var utc = rawAt.ToUniversalTime();
            if (
                utc.Ticks % 10L != 0
                || utc < BrewSessionValidation.MinTimestampUtc
                || utc > BrewSessionValidation.MaxTimestampUtc
            )
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedAt");
                return false;
            }

            if (resolvedTzInfo is not null)
            {
                var localDate = DateOnly.FromDateTime(
                    TimeZoneInfo.ConvertTime(utc, resolvedTzInfo).DateTime
                );
                if (localDate != obs.ObservedOn)
                {
                    error = new CommandError(CommandFailureKind.InvalidRequest, "ObservedOn");
                    return false;
                }
            }

            normalizedObservedAt = utc;
        }

        if (!TryNormalizeDictionary(obs.Stage, allowedStages, "Stage", out var stage, out error))
        {
            return false;
        }

        if (
            string.Equals(kind, "PH", StringComparison.Ordinal)
            && !string.Equals(stage, "Mash", StringComparison.Ordinal)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Stage");
            return false;
        }

        if (obs.StepId.HasValue && obs.StepId.Value == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "StepId");
            return false;
        }

        if (
            !TryNormalizeDictionary(
                obs.FermentationContext,
                allowedContexts,
                "FermentationContext",
                out var fermentationContext,
                out error
            )
        )
        {
            return false;
        }

        decimal? normalizedTempC = null;
        if (obs.TemperatureC.HasValue)
        {
            var temp = obs.TemperatureC.Value;
            if (temp < minTemperatureC || !FitsPostgresNumeric(temp, precision: 18, scale: 6))
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "TemperatureC");
                return false;
            }

            normalizedTempC = temp == 0m ? 0m : temp;
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                obs.Notes,
                "Notes",
                out var normalizedNotes,
                out error
            )
        )
        {
            return false;
        }

        normalized = new BrewObservationInput(
            kind,
            normalizedRawValue,
            obs.ObservedOn,
            normalizedUnit,
            normalizedMethod,
            obs.DeviceId,
            normalizedTimeZone,
            normalizedObservedAt,
            stage,
            obs.StepId,
            fermentationContext,
            normalizedTempC,
            normalizedNotes
        );
        error = null;
        return true;
    }

    private static bool TryNormalizeDictionary(
        string? raw,
        Dictionary<string, string> allowed,
        string fieldName,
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
        if (!allowed.TryGetValue(trimmed, out var canonical))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = canonical;
        error = null;
        return true;
    }

    private static bool FitsPostgresNumeric(decimal value, int precision, int scale)
    {
        var absText = Math.Abs(value).ToString(CultureInfo.InvariantCulture);
        var dotIndex = absText.IndexOf('.', StringComparison.Ordinal);
        string intPart;
        string fracPart;
        if (dotIndex < 0)
        {
            intPart = absText;
            fracPart = string.Empty;
        }
        else
        {
            intPart = absText[..dotIndex];
            fracPart = absText[(dotIndex + 1)..].TrimEnd('0');
        }

        intPart = intPart.TrimStart('0');
        return fracPart.Length <= scale && intPart.Length <= precision - scale;
    }

    private static bool IsLowerHex64(string value)
    {
        if (value.Length != 64)
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (ch is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }
}
