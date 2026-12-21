using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public static class BrewMeasurementSelectionValidation
{
    private static readonly Dictionary<string, string> allowedRoles = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["OG"] = "OG",
        ["FG"] = "FG",
        ["PreBoilGravity"] = "PreBoilGravity",
        ["PreBoilVolume"] = "PreBoilVolume",
        ["PostBoilVolume"] = "PostBoilVolume",
        ["IntoFermenterVolume"] = "IntoFermenterVolume",
        ["PackagedVolume"] = "PackagedVolume",
    };

    private static readonly Dictionary<string, string> allowedActions = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Set"] = "Set",
        ["Clear"] = "Clear",
    };

    public static bool TryValidateChangeSelection(
        ChangeBrewMeasurementSelectionCommand? command,
        out ChangeBrewMeasurementSelectionCommand? normalized,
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

        if (!TryNormalizeDictionary(command.Role, allowedRoles, "Role", out var role, out error))
        {
            return false;
        }

        if (
            !TryNormalizeDictionary(
                command.Action,
                allowedActions,
                "Action",
                out var action,
                out error
            )
        )
        {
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

        normalized = new ChangeBrewMeasurementSelectionCommand(
            normalizedKey,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            role,
            action,
            command.MeasurementId,
            command.ExpectedCurrentRevisionId,
            normalizedPreviewHash
        );
        error = null;
        return true;
    }

    public static bool TryValidateCorrect(
        CorrectBrewMeasurementCommand? command,
        out CorrectBrewMeasurementCommand? normalized,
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

        normalized = new CorrectBrewMeasurementCommand(
            normalizedKey,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            command.MeasurementId,
            command.ExpectedCurrentRevisionId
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
