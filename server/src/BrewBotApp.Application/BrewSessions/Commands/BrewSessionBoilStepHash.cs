using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Application.BrewSessions.Commands;

public static class BrewSessionBoilStepHash
{
    public static string ComputeChangeBoilStepHash(
        ChangeBrewSessionBoilStepCommand normalizedCommand
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);

        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("brew-session-boil-step-change:v1");
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        writer.WriteString(normalizedCommand.Action);
        writer.WriteGuid(normalizedCommand.StepId);
        writer.WriteInt64(normalizedCommand.ExpectedStepConcurrencyVersion);
        writer.WriteNullableString(normalizedCommand.ConfirmedPreviewHash);
        return writer.ComputeHexHash();
    }

    public static string ComputePreviewHash(
        Guid ownerId,
        ChangeBrewSessionBoilStepCommand normalizedCommand,
        long currentSessionConcurrencyVersion,
        Guid brewPlanId,
        Guid planRevisionId,
        BrewSessionBoilStepSnapshot currentSelection,
        BrewSessionBoilStepSnapshot? proposedSelection,
        Guid? currentCalculationId,
        IReadOnlyList<string> consequenceCodes,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset expiresAtUtc
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedCommand);
        ArgumentNullException.ThrowIfNull(currentSelection);
        ArgumentNullException.ThrowIfNull(consequenceCodes);

        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("brew-session-boil-step-preview:v1");
        writer.WriteGuid(ownerId);
        writer.WriteString(normalizedCommand.IdempotencyKey);
        writer.WriteGuid(normalizedCommand.BrewSessionId);
        writer.WriteInt64(normalizedCommand.ExpectedSessionConcurrencyVersion);
        writer.WriteString(normalizedCommand.Action);
        writer.WriteGuid(normalizedCommand.StepId);
        writer.WriteInt64(normalizedCommand.ExpectedStepConcurrencyVersion);
        writer.WriteInt64(currentSessionConcurrencyVersion);
        writer.WriteGuid(brewPlanId);
        writer.WriteGuid(planRevisionId);
        writer.WriteBool(true);
        WriteSnapshot(writer, currentSelection);

        if (proposedSelection is null)
        {
            writer.WriteBool(false);
        }
        else
        {
            writer.WriteBool(true);
            WriteSnapshot(writer, proposedSelection);
        }

        WriteNullableGuid(writer, currentCalculationId);
        writer.WriteInt32(consequenceCodes.Count);
        foreach (var code in consequenceCodes)
        {
            writer.WriteString(code);
        }

        writer.WriteInt64(BrewSessionValidation.NormalizeUtcToMicroseconds(issuedAtUtc).Ticks);
        writer.WriteInt64(BrewSessionValidation.NormalizeUtcToMicroseconds(expiresAtUtc).Ticks);
        return writer.ComputeHexHash();
    }

    private static void WriteSnapshot(
        BrewSessionRequestHashWriter writer,
        BrewSessionBoilStepSnapshot snapshot
    )
    {
        writer.WriteGuid(snapshot.StepId);
        writer.WriteInt64(snapshot.ConcurrencyVersion);
        writer.WriteString(snapshot.Kind);
        writer.WriteString(snapshot.NameSnapshot);
        writer.WriteString(snapshot.Status);
        writer.WriteNullableUtcDateTimeOffset(snapshot.ActualStartAt);
        writer.WriteNullableUtcDateTimeOffset(snapshot.ActualEndAt);
    }

    private static void WriteNullableGuid(BrewSessionRequestHashWriter writer, Guid? value)
    {
        writer.WriteBool(value.HasValue);
        if (value.HasValue)
        {
            writer.WriteGuid(value.Value);
        }
    }
}
