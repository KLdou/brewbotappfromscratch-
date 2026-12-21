using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewSessions;

namespace BrewBotApp.Application.BrewMeasurements.Commands;

public static class BrewActualResultHash
{
    public static string ComputeRecalculateHash(
        RecalculateBrewActualResultCommand normalizedCommand
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("brew-actual-result-recalculate:v1");
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        return writer.ComputeHexHash();
    }
}
