using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionTransitionStageRequestHash
{
    public static string Compute(PreparedTransitionBrewSessionStage command)
    {
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("BrewSessionTransitionStage");
        writer.WriteGuid(command.BrewSessionId);
        writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
        writer.WriteString(command.TargetStatus);
        writer.WriteNullableString(command.StageKind);
        writer.WriteNullableString(command.StageName);
        writer.WriteNullableUtcDateTimeOffset(command.OccurredAt);
        writer.WriteNullableDecimal(command.TargetTemperatureMinC);
        writer.WriteNullableDecimal(command.TargetTemperatureMaxC);
        writer.WriteNullableString(command.StartStepId?.ToString("D"));
        writer.WriteNullableString(command.CompleteStepId?.ToString("D"));
        writer.WriteNullableString(command.FillEquipmentId?.ToString("D"));
        writer.WriteNullableString(command.FillPlanEquipmentId?.ToString("D"));
        writer.WriteNullableString(command.FillRole);
        writer.WriteNullableString(command.Notes);
        return writer.ComputeHexHash();
    }
}
