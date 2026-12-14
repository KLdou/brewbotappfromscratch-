using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

internal static class BrewSessionUsageCorrectionRequestHash
{
    public static string Compute(PreparedCorrectBrewIngredientUsage command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString("CorrectBrewIngredientUsage:v1");
        writer.WriteGuid(command.BrewSessionId);
        writer.WriteGuid(command.UsageId);
        writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
        writer.WriteNullableInt64(command.ExpectedUsageConcurrencyVersion);
        writer.WriteNullableInt64(command.ExpectedPackageConcurrencyVersion);
        writer.WriteBool(command.VoidUsage);
        writer.WriteNullableDecimal(command.NewAmount);
        writer.WriteNullableString(command.ReplacementInventoryItemId?.ToString("D"));
        writer.WriteNullableInt64(command.ExpectedReplacementPackageConcurrencyVersion);
        WriteNullableGuidPatch(writer, command.PlanIngredientId);
        writer.WriteNullableStringPatch(command.OriginalName);
        writer.WriteNullableStringPatch(command.IngredientKind);
        writer.WriteNullableStringPatch(command.ManufacturerName);
        writer.WriteNullableStringPatch(command.CountryOfOrigin);
        writer.WriteNullableStringPatch(command.Form);
        WriteNullableIntPatch(writer, command.CropYear);
        WriteNullableDecimalPatch(writer, command.AlphaAcidPercent);
        WriteNullableDecimalPatch(writer, command.ColorEbc);
        WriteNullableDecimalPatch(writer, command.ExtractPercent);
        writer.WriteNullableStringPatch(command.ExtractBasis);
        WriteNullableDecimalPatch(writer, command.MoisturePercent);
        WriteNullableDecimalPatch(writer, command.ConcentrationPercent);
        writer.WriteNullableStringPatch(command.ConcentrationBasis);
        WriteNullableDecimalPatch(writer, command.DensityGPerMl);
        writer.WriteNullableStringPatch(command.GrainState);
        WriteNullableDateTimeOffsetPatch(writer, command.OccurredAt);
        writer.WriteNullableStringPatch(command.Notes);
        writer.WriteNullableString(command.Reason);
        writer.WriteBool(command.ConfirmCrossPlanReservationImpact);
        writer.WriteNullableString(command.TargetAffectedPlanId?.ToString("D"));
        writer.WriteBool(command.ConfirmTerminalSessionMutation);
        return writer.ComputeHexHash();
    }

    private static void WriteNullableGuidPatch(
        BrewSessionRequestHashWriter writer,
        BrewSessionFieldPatch<Guid?> patch
    )
    {
        if (!patch.IsSpecified)
        {
            writer.WriteInt32(0);
            return;
        }

        if (!patch.Value.HasValue)
        {
            writer.WriteInt32(1);
            return;
        }

        writer.WriteInt32(2);
        writer.WriteGuid(patch.Value.Value);
    }

    private static void WriteNullableIntPatch(
        BrewSessionRequestHashWriter writer,
        BrewSessionFieldPatch<int?> patch
    )
    {
        if (!patch.IsSpecified)
        {
            writer.WriteInt32(0);
            return;
        }

        if (!patch.Value.HasValue)
        {
            writer.WriteInt32(1);
            return;
        }

        writer.WriteInt32(2);
        writer.WriteInt32(patch.Value.Value);
    }

    private static void WriteNullableDecimalPatch(
        BrewSessionRequestHashWriter writer,
        BrewSessionFieldPatch<decimal?> patch
    )
    {
        if (!patch.IsSpecified)
        {
            writer.WriteInt32(0);
            return;
        }

        if (!patch.Value.HasValue)
        {
            writer.WriteInt32(1);
            return;
        }

        writer.WriteInt32(2);
        writer.WriteNullableDecimal(patch.Value.Value);
    }

    private static void WriteNullableDateTimeOffsetPatch(
        BrewSessionRequestHashWriter writer,
        BrewSessionFieldPatch<DateTimeOffset?> patch
    )
    {
        if (!patch.IsSpecified)
        {
            writer.WriteInt32(0);
            return;
        }

        if (!patch.Value.HasValue)
        {
            writer.WriteInt32(1);
            return;
        }

        writer.WriteInt32(2);
        writer.WriteNullableUtcDateTimeOffset(patch.Value.Value);
    }
}
