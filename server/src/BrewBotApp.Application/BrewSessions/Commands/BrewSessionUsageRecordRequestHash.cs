using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Application.BrewSessions.Commands;

public static class BrewSessionUsageRecordRequestHash
{
    public static string Compute(
        Guid brewSessionId,
        long expectedSessionConcurrencyVersion,
        string stockMode,
        Guid? inventoryItemId,
        long? expectedPackageConcurrencyVersion,
        Guid? canonicalIngredientId,
        string? originalName,
        Guid? planIngredientId,
        decimal amount,
        string unit,
        string? ingredientKind,
        string? manufacturerName,
        string? countryOfOrigin,
        string? form,
        int? cropYear,
        decimal? alphaAcidPercent,
        decimal? colorEbc,
        decimal? extractPercent,
        string? extractBasis,
        decimal? moisturePercent,
        decimal? concentrationPercent,
        string? concentrationBasis,
        decimal? densityGPerMl,
        string? grainState,
        DateTimeOffset? occurredAt,
        string? notes,
        bool confirmCrossPlanReservationImpact,
        Guid? targetAffectedPlanId,
        bool confirmTerminalSessionMutation,
        bool outsidePlan = false,
        bool confirmSiblingReservationImpact = false,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>? explicitAffectedPlanChoices =
            null,
        bool confirmOwnReservationImpact = false,
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? explicitSiblingLineChoices =
            null
    )
    {
        var hasChoices = explicitAffectedPlanChoices is { Count: > 0 };
        var hasSiblingChoices = explicitSiblingLineChoices is { Count: > 0 };
        var useV5 = hasSiblingChoices;
        var useV4 = !useV5 && confirmOwnReservationImpact;
        var useV3 = !useV5 && !useV4 && (confirmSiblingReservationImpact || hasChoices);
        var versionTag = useV5
            ? "RecordBrewIngredientUsage:v5"
            : (
                useV4
                    ? "RecordBrewIngredientUsage:v4"
                    : (
                        useV3
                            ? "RecordBrewIngredientUsage:v3"
                            : (
                                outsidePlan
                                    ? "RecordBrewIngredientUsage:v2"
                                    : "RecordBrewIngredientUsage:v1"
                            )
                    )
            );

        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(versionTag);
        writer.WriteGuid(brewSessionId);
        writer.WriteInt64(expectedSessionConcurrencyVersion);
        writer.WriteString(stockMode);
        writer.WriteNullableString(inventoryItemId?.ToString("D"));
        writer.WriteNullableInt64(expectedPackageConcurrencyVersion);
        writer.WriteNullableString(canonicalIngredientId?.ToString("D"));
        writer.WriteNullableString(originalName);
        writer.WriteNullableString(planIngredientId?.ToString("D"));
        writer.WriteNullableDecimal(amount);
        writer.WriteString(unit);
        writer.WriteNullableString(ingredientKind);
        writer.WriteNullableString(manufacturerName);
        writer.WriteNullableString(countryOfOrigin);
        writer.WriteNullableString(form);
        writer.WriteNullableInt64(cropYear);
        writer.WriteNullableDecimal(alphaAcidPercent);
        writer.WriteNullableDecimal(colorEbc);
        writer.WriteNullableDecimal(extractPercent);
        writer.WriteNullableString(extractBasis);
        writer.WriteNullableDecimal(moisturePercent);
        writer.WriteNullableDecimal(concentrationPercent);
        writer.WriteNullableString(concentrationBasis);
        writer.WriteNullableDecimal(densityGPerMl);
        writer.WriteNullableString(grainState);
        writer.WriteNullableUtcDateTimeOffset(occurredAt);
        writer.WriteNullableString(notes);
        writer.WriteBool(confirmCrossPlanReservationImpact);
        writer.WriteNullableString(targetAffectedPlanId?.ToString("D"));
        writer.WriteBool(confirmTerminalSessionMutation);
        if (useV5)
        {
            writer.WriteBool(outsidePlan);
            writer.WriteBool(confirmSiblingReservationImpact);
            WriteScopedChoices(writer, explicitAffectedPlanChoices);
            writer.WriteBool(confirmOwnReservationImpact);
            WriteScopedSiblingChoices(writer, explicitSiblingLineChoices);
        }
        else if (useV4)
        {
            writer.WriteBool(outsidePlan);
            writer.WriteBool(confirmSiblingReservationImpact);
            WriteScopedChoices(writer, explicitAffectedPlanChoices);
            writer.WriteBool(confirmOwnReservationImpact);
        }
        else if (useV3)
        {
            writer.WriteBool(outsidePlan);
            writer.WriteBool(confirmSiblingReservationImpact);
            WriteScopedChoices(writer, explicitAffectedPlanChoices);
        }
        else if (outsidePlan)
        {
            writer.WriteBool(true);
        }

        return writer.ComputeHexHash();
    }

    public static string ComputeImpactPreviewIntentHash(
        PreparedRecordBrewIngredientUsage command,
        Guid? resolvedPlanIngredientId
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        var hasSiblingChoices = command.ExplicitSiblingLineChoices is { Count: > 0 };
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(
            hasSiblingChoices
                ? "RecordBrewIngredientUsageIntent:v2"
                : "RecordBrewIngredientUsageIntent:v1"
        );
        writer.WriteGuid(command.BrewSessionId);
        writer.WriteInt64(command.ExpectedSessionConcurrencyVersion);
        writer.WriteString(command.StockMode);
        writer.WriteNullableString(command.InventoryItemId?.ToString("D"));
        writer.WriteNullableInt64(command.ExpectedPackageConcurrencyVersion);
        writer.WriteNullableString(command.CanonicalIngredientId?.ToString("D"));
        writer.WriteNullableString(command.OriginalName);
        writer.WriteNullableString(resolvedPlanIngredientId?.ToString("D"));
        writer.WriteBool(command.OutsidePlan);
        writer.WriteNullableDecimal(command.Amount);
        writer.WriteString(command.Unit);
        writer.WriteNullableString(command.IngredientKind);
        writer.WriteNullableString(command.ManufacturerName);
        writer.WriteNullableString(command.CountryOfOrigin);
        writer.WriteNullableString(command.Form);
        writer.WriteNullableInt64(command.CropYear);
        writer.WriteNullableDecimal(command.AlphaAcidPercent);
        writer.WriteNullableDecimal(command.ColorEbc);
        writer.WriteNullableDecimal(command.ExtractPercent);
        writer.WriteNullableString(command.ExtractBasis);
        writer.WriteNullableDecimal(command.MoisturePercent);
        writer.WriteNullableDecimal(command.ConcentrationPercent);
        writer.WriteNullableString(command.ConcentrationBasis);
        writer.WriteNullableDecimal(command.DensityGPerMl);
        writer.WriteNullableString(command.GrainState);
        writer.WriteNullableUtcDateTimeOffset(command.OccurredAt);
        writer.WriteNullableString(command.Notes);
        // Consent flags (ConfirmCrossPlanReservationImpact, ConfirmSiblingReservationImpact,
        // ConfirmOwnReservationImpact, ConfirmTerminalSessionMutation, ConfirmedPreviewHash)
        // are intentionally neutralized.
        writer.WriteNullableString(command.TargetAffectedPlanId?.ToString("D"));
        WriteScopedChoices(writer, command.ExplicitAffectedPlanChoices);
        if (hasSiblingChoices)
        {
            WriteScopedSiblingChoices(writer, command.ExplicitSiblingLineChoices);
        }
        return writer.ComputeHexHash();
    }

    public static string ComputeImpactPreviewHash(
        Guid ownerId,
        string idempotencyKey,
        string operationKind,
        string previewIntentHash,
        Guid brewSessionId,
        string sessionStatus,
        long sessionConcurrencyVersion,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid? resolvedPlanIngredientId,
        bool outsidePlan,
        bool requiresOtherPlanConfirmation,
        bool requiresSiblingConfirmation,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice> resolvedChoices,
        IReadOnlyList<BrewUsageAffectedPackagePreview> packages,
        IReadOnlyList<BrewUsageReservationPreviewLine> changes,
        DateTimeOffset issuedAtUtc,
        DateTimeOffset expiresAtUtc,
        bool requiresOwnReservationConfirmation = false,
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? resolvedSiblingChoices =
            null
    )
    {
        ArgumentNullException.ThrowIfNull(resolvedChoices);
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(changes);

        var hasSiblingChoices = resolvedSiblingChoices is { Count: > 0 };
        var writer = new BrewSessionRequestHashWriter();
        writer.WriteString(
            hasSiblingChoices
                ? "brew-session-usage-impact-preview:v3"
                : (
                    requiresOwnReservationConfirmation
                        ? "brew-session-usage-impact-preview:v2"
                        : "brew-session-usage-impact-preview:v1"
                )
        );
        writer.WriteGuid(ownerId);
        writer.WriteString(idempotencyKey);
        writer.WriteString(operationKind);
        writer.WriteString(previewIntentHash);
        writer.WriteGuid(brewSessionId);
        writer.WriteString(sessionStatus);
        writer.WriteInt64(sessionConcurrencyVersion);
        writer.WriteGuid(brewPlanId);
        writer.WriteGuid(planRevisionId);
        writer.WriteNullableString(resolvedPlanIngredientId?.ToString("D"));
        writer.WriteBool(outsidePlan);
        writer.WriteBool(requiresOtherPlanConfirmation);
        writer.WriteBool(requiresSiblingConfirmation);
        if (hasSiblingChoices)
        {
            writer.WriteBool(requiresOwnReservationConfirmation);
            WriteScopedChoices(writer, resolvedChoices);
            WriteScopedSiblingChoices(writer, resolvedSiblingChoices);
        }
        else
        {
            if (requiresOwnReservationConfirmation)
            {
                writer.WriteBool(true);
            }
            WriteScopedChoices(writer, resolvedChoices);
        }

        writer.WriteInt32(packages.Count);
        foreach (var pkg in packages)
        {
            writer.WriteGuid(pkg.PackageId);
            writer.WriteNullableString(pkg.CanonicalIngredientId?.ToString("D"));
            writer.WriteString(pkg.Unit);
            writer.WriteNullableDecimal(pkg.AmountBefore);
            writer.WriteNullableDecimal(pkg.AmountAfter);
            writer.WriteInt64(pkg.PackageConcurrencyVersion);
        }

        writer.WriteInt32(changes.Count);
        foreach (var c in changes)
        {
            writer.WriteGuid(c.ReservationId);
            writer.WriteGuid(c.BrewPlanId);
            writer.WriteGuid(c.PlanRevisionId);
            writer.WriteGuid(c.PlanIngredientId);
            writer.WriteNullableString(c.PlanName);
            writer.WriteNullableUtcDateTimeOffset(c.ScheduledAt);
            writer.WriteNullableString(
                c.ScheduledOn?.ToString(
                    "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture
                )
            );
            writer.WriteInt32((int)c.Kind);
            writer.WriteBool(c.Scope.HasValue);
            if (c.Scope.HasValue)
            {
                writer.WriteInt32((int)c.Scope.Value);
            }

            writer.WriteString(c.Unit);
            writer.WriteNullableDecimal(c.OldFulfilledAmount);
            writer.WriteNullableDecimal(c.NewFulfilledAmount);
            writer.WriteNullableDecimal(c.OldReservedAmount);
            writer.WriteNullableDecimal(c.NewReservedAmount);
            writer.WriteNullableDecimal(c.ProposedReductionAmount);
            writer.WriteNullableDecimal(c.ResultingDeficitAmount);
            writer.WriteString(c.OldStatus);
            writer.WriteString(c.NewStatus);
            writer.WriteInt64(c.ReservationConcurrencyVersion);
        }

        writer.WriteInt64(BrewSessionValidation.NormalizeUtcToMicroseconds(issuedAtUtc).Ticks);
        writer.WriteInt64(BrewSessionValidation.NormalizeUtcToMicroseconds(expiresAtUtc).Ticks);
        return writer.ComputeHexHash();
    }

    internal static void WriteScopedChoices(
        BrewSessionRequestHashWriter writer,
        IReadOnlyList<BrewSessionUsageProjection.ScopedPlanChoice>? choices
    )
    {
        if (choices is null || choices.Count == 0)
        {
            writer.WriteInt32(0);
            return;
        }

        writer.WriteInt32(choices.Count);
        foreach (var choice in choices)
        {
            writer.WriteInt32((int)choice.PoolKey.Scope);
            writer.WriteGuid(choice.PoolKey.TargetId);
            writer.WriteString(choice.PoolKey.Unit);
            writer.WriteGuid(choice.BrewPlanId);
        }
    }

    internal static void WriteScopedSiblingChoices(
        BrewSessionRequestHashWriter writer,
        IReadOnlyList<BrewSessionUsageProjection.ScopedSiblingLineChoice>? choices
    )
    {
        if (choices is null || choices.Count == 0)
        {
            writer.WriteInt32(0);
            return;
        }

        writer.WriteInt32(choices.Count);
        foreach (var choice in choices)
        {
            writer.WriteInt32((int)choice.PoolKey.Scope);
            writer.WriteGuid(choice.PoolKey.TargetId);
            writer.WriteString(choice.PoolKey.Unit);
            writer.WriteGuid(choice.PlanIngredientId);
        }
    }
}
