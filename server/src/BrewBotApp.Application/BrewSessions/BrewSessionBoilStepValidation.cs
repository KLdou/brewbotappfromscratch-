using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

public static class BrewSessionBoilStepValidation
{
    private static readonly Dictionary<string, string> allowedActions = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Set"] = "Set",
        ["Clear"] = "Clear",
    };

    private static readonly HashSet<string> knownStepKinds = new(StringComparer.Ordinal)
    {
        "Action",
        "Timed",
        "Wait",
        "Measurement",
        "Heating",
        "Fermentation",
    };

    private static readonly HashSet<string> knownStepStatuses = new(StringComparer.Ordinal)
    {
        "Pending",
        "Active",
        "Completed",
        "Skipped",
        "Cancelled",
    };

    public static bool TryValidateChangeBoilStep(
        ChangeBrewSessionBoilStepCommand? command,
        out ChangeBrewSessionBoilStepCommand? normalized,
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

        if (command.ExpectedSessionConcurrencyVersion < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedSessionConcurrencyVersion"
            );
            return false;
        }

        if (string.IsNullOrWhiteSpace(command.Action) || command.Action.Contains('\0'))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Action");
            return false;
        }

        if (!allowedActions.TryGetValue(command.Action.Trim(), out var normalizedAction))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Action");
            return false;
        }

        if (command.StepId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "StepId");
            return false;
        }

        if (command.ExpectedStepConcurrencyVersion < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedStepConcurrencyVersion"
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

        normalized = new ChangeBrewSessionBoilStepCommand(
            normalizedKey,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion,
            normalizedAction,
            command.StepId,
            command.ExpectedStepConcurrencyVersion,
            normalizedPreviewHash
        );
        error = null;
        return true;
    }

    public static bool IsLowerHex64(string value)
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

    public static bool IsWritableSessionStatus(string status) =>
        string.Equals(status, "Brewing", StringComparison.Ordinal)
        || string.Equals(status, "Fermenting", StringComparison.Ordinal)
        || string.Equals(status, "Packaging", StringComparison.Ordinal)
        || string.Equals(status, "Completed", StringComparison.Ordinal);

    public static bool IsKnownStepKind(string kind) => knownStepKinds.Contains(kind);

    public static bool IsKnownStepStatus(string status) => knownStepStatuses.Contains(status);

    public static bool IsSelectableBoilStepStatus(string status) =>
        string.Equals(status, "Pending", StringComparison.Ordinal)
        || string.Equals(status, "Active", StringComparison.Ordinal)
        || string.Equals(status, "Completed", StringComparison.Ordinal);

    public static bool HasSubMicrosecondPrecision(DateTimeOffset? value) =>
        value.HasValue && value.Value.UtcTicks % 10L != 0L;

    public static DateTimeOffset NormalizeUtcToMicroseconds(DateTimeOffset value) =>
        BrewSessionValidation.NormalizeUtcToMicroseconds(value);

    public static bool HasCompletedPositiveBoilInterval(BrewSessionBoilStepSnapshot? snapshot) =>
        snapshot is not null
        && string.Equals(snapshot.Status, "Completed", StringComparison.Ordinal)
        && snapshot.ActualStartAt.HasValue
        && snapshot.ActualEndAt.HasValue
        && snapshot.ActualStartAt.Value.ToUniversalTime()
            < snapshot.ActualEndAt.Value.ToUniversalTime();

    public static IReadOnlyList<string> BuildConsequences(
        string action,
        Guid? currentCalculationId,
        BrewSessionBoilStepSnapshot? proposedSelection
    )
    {
        var isClear = string.Equals(action, "Clear", StringComparison.Ordinal);
        var list = new List<string>
        {
            isClear
                ? "Current boil step selection will be cleared while preserving step history and measurements."
                : "Current boil step selection will be replaced with the selected step while preserving step history and measurements.",
        };

        if (currentCalculationId.HasValue)
        {
            list.Add(
                $"Current session calculation {currentCalculationId.Value:D} will be replaced with a new ActualResult calculation while preserving historical calculations."
            );
        }
        else
        {
            list.Add("A new ActualResult session calculation will be created.");
        }

        list.Add(
            "Changing the boil step changes the actual boil interval used to match hop additions and calculate Tinseth IBU."
        );

        if (isClear)
        {
            list.Add("Tinseth IBU will be unavailable while no boil step is selected.");
        }
        else if (!HasCompletedPositiveBoilInterval(proposedSelection))
        {
            list.Add(
                "The proposed boil step does not currently have a completed positive actual interval (ActualStartAt < ActualEndAt); Tinseth IBU will be unavailable until it is completed with valid bounds."
            );
        }

        return list;
    }

    public static IReadOnlyList<string> BuildConsequenceCodes(
        string action,
        Guid? currentCalculationId,
        BrewSessionBoilStepSnapshot? proposedSelection
    )
    {
        var isClear = string.Equals(action, "Clear", StringComparison.Ordinal);
        var codes = new List<string>
        {
            isClear ? "BoilStepCleared" : "BoilStepReplaced",
            currentCalculationId.HasValue ? "CurrentCalculationReplaced" : "ActualResultCreated",
            "BoilIntervalChangedAffectsHopAdditionsAndTinsethIbu",
        };

        if (isClear)
        {
            codes.Add("IbuUnavailableWithoutBoilStep");
        }
        else if (!HasCompletedPositiveBoilInterval(proposedSelection))
        {
            codes.Add("IbuUnavailableWithoutCompletedPositiveBoilInterval");
        }

        return codes;
    }
}
