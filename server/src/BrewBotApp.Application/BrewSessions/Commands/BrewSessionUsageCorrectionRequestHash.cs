using BrewBotApp.Application.BrewSessions.Models.Commands;

namespace BrewBotApp.Application.BrewSessions.Commands;

public sealed record BrewUsageCorrectionAssociateReversalBinding(
    Guid ReversesAllocationId,
    Guid TransactionId,
    Guid InventoryItemId,
    decimal Amount
);

public sealed record BrewUsageCorrectionPreviewBinding(
    string CorrectionKind,
    Guid OldUsageId,
    Guid OldCurrentRevisionId,
    int OldRevisionNumber,
    long OldUsageConcurrencyVersion,
    Guid? OldPersistedPlanIngredientId,
    Guid? OldEffectivePlanIngredientId,
    bool OldRecoveredFromLegacyEvent,
    Guid? OldInventoryItemId,
    long? OldPackageConcurrencyVersion,
    decimal OldAmount,
    string Unit,
    Guid? NewEffectivePlanIngredientId,
    Guid? NewInventoryItemId,
    long? NewPackageConcurrencyVersion,
    decimal NewAmount,
    bool IsVoid,
    decimal StockReturnAmount,
    decimal StockIncreaseAmount,
    Guid? StockCorrectionOfTransactionId,
    IReadOnlyList<KeyValuePair<Guid, decimal>> OrderedPackageDeltas,
    IReadOnlyList<BrewUsageCorrectionAssociateReversalBinding> OrderedAssociateReversals
);

public static class BrewSessionUsageCorrectionRequestHash
{
    public static string Compute(PreparedCorrectBrewIngredientUsage command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var hasChoices = command.ExplicitAffectedPlanChoices is { Count: > 0 };
        var hasSiblingChoices = command.ExplicitSiblingLineChoices is { Count: > 0 };
        var useV4 = hasSiblingChoices;
        var useV3 = !useV4 && command.ConfirmOwnReservationImpact;
        var useV2 = !useV4 && !useV3 && (command.ConfirmSiblingReservationImpact || hasChoices);
        var versionTag = useV4
            ? "CorrectBrewIngredientUsage:v4"
            : (
                useV3
                    ? "CorrectBrewIngredientUsage:v3"
                    : (useV2 ? "CorrectBrewIngredientUsage:v2" : "CorrectBrewIngredientUsage:v1")
            );

        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(versionTag);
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
        if (useV4)
        {
            writer.WriteBool(command.ConfirmSiblingReservationImpact);
            BrewSessionUsageRecordRequestHash.WriteScopedChoices(
                writer,
                command.ExplicitAffectedPlanChoices
            );
            writer.WriteBool(command.ConfirmOwnReservationImpact);
            BrewSessionUsageRecordRequestHash.WriteScopedSiblingChoices(
                writer,
                command.ExplicitSiblingLineChoices
            );
        }
        else if (useV3)
        {
            writer.WriteBool(command.ConfirmSiblingReservationImpact);
            BrewSessionUsageRecordRequestHash.WriteScopedChoices(
                writer,
                command.ExplicitAffectedPlanChoices
            );
            writer.WriteBool(command.ConfirmOwnReservationImpact);
        }
        else if (useV2)
        {
            writer.WriteBool(command.ConfirmSiblingReservationImpact);
            BrewSessionUsageRecordRequestHash.WriteScopedChoices(
                writer,
                command.ExplicitAffectedPlanChoices
            );
        }

        return writer.ComputeHexHash();
    }

    public static string ComputeImpactPreviewIntentHash(
        PreparedCorrectBrewIngredientUsage command,
        BrewUsageCorrectionPreviewBinding binding
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(binding);

        var hasSiblingChoices = command.ExplicitSiblingLineChoices is { Count: > 0 };
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(
            hasSiblingChoices
                ? "CorrectBrewIngredientUsageIntent:v2"
                : "CorrectBrewIngredientUsageIntent:v1"
        );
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
        // Consent flags (ConfirmCrossPlanReservationImpact, ConfirmSiblingReservationImpact,
        // ConfirmOwnReservationImpact, ConfirmTerminalSessionMutation, ConfirmedPreviewHash)
        // are intentionally neutralized.
        writer.WriteNullableString(command.TargetAffectedPlanId?.ToString("D"));
        BrewSessionUsageRecordRequestHash.WriteScopedChoices(
            writer,
            command.ExplicitAffectedPlanChoices
        );
        if (hasSiblingChoices)
        {
            BrewSessionUsageRecordRequestHash.WriteScopedSiblingChoices(
                writer,
                command.ExplicitSiblingLineChoices
            );
        }

        writer.WriteString(binding.CorrectionKind);
        writer.WriteGuid(binding.OldUsageId);
        writer.WriteGuid(binding.OldCurrentRevisionId);
        writer.WriteInt32(binding.OldRevisionNumber);
        writer.WriteInt64(binding.OldUsageConcurrencyVersion);
        writer.WriteNullableString(binding.OldPersistedPlanIngredientId?.ToString("D"));
        writer.WriteNullableString(binding.OldEffectivePlanIngredientId?.ToString("D"));
        writer.WriteBool(binding.OldRecoveredFromLegacyEvent);
        writer.WriteNullableString(binding.OldInventoryItemId?.ToString("D"));
        writer.WriteNullableInt64(binding.OldPackageConcurrencyVersion);
        writer.WriteNullableDecimal(binding.OldAmount);
        writer.WriteString(binding.Unit);
        writer.WriteNullableString(binding.NewEffectivePlanIngredientId?.ToString("D"));
        writer.WriteNullableString(binding.NewInventoryItemId?.ToString("D"));
        writer.WriteNullableInt64(binding.NewPackageConcurrencyVersion);
        writer.WriteNullableDecimal(binding.NewAmount);
        writer.WriteBool(binding.IsVoid);
        writer.WriteNullableDecimal(binding.StockReturnAmount);
        writer.WriteNullableDecimal(binding.StockIncreaseAmount);
        writer.WriteNullableString(binding.StockCorrectionOfTransactionId?.ToString("D"));

        writer.WriteInt32(binding.OrderedPackageDeltas.Count);
        foreach (var delta in binding.OrderedPackageDeltas)
        {
            writer.WriteGuid(delta.Key);
            writer.WriteNullableDecimal(delta.Value);
        }

        writer.WriteInt32(binding.OrderedAssociateReversals.Count);
        foreach (var rev in binding.OrderedAssociateReversals)
        {
            writer.WriteGuid(rev.ReversesAllocationId);
            writer.WriteGuid(rev.TransactionId);
            writer.WriteGuid(rev.InventoryItemId);
            writer.WriteNullableDecimal(rev.Amount);
        }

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
