using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public static class BrewActualResultValidation
{
    public static bool TryValidateRecalculate(
        RecalculateBrewActualResultCommand? command,
        out RecalculateBrewActualResultCommand? normalized,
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

        normalized = new RecalculateBrewActualResultCommand(
            normalizedKey,
            command.BrewSessionId,
            command.ExpectedSessionConcurrencyVersion
        );
        error = null;
        return true;
    }

    public static bool IsWritableSessionStatus(string status) =>
        string.Equals(status, "Brewing", StringComparison.Ordinal)
        || string.Equals(status, "Fermenting", StringComparison.Ordinal)
        || string.Equals(status, "Packaging", StringComparison.Ordinal)
        || string.Equals(status, "Completed", StringComparison.Ordinal);

    public static DateTimeOffset NormalizeUtcToMicroseconds(DateTimeOffset value) =>
        BrewSessionValidation.NormalizeUtcToMicroseconds(value);
}
