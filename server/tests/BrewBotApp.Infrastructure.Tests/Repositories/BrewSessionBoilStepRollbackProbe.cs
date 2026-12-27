using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewSessionBoilStepTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal static class BrewSessionBoilStepRollbackProbe
{
    internal sealed record SeededInputs(
        IReadOnlyList<(string Role, Guid RevisionId)> ExpectedMeasurementInputs,
        Guid ExpectedUsageRevisionId
    );

    internal sealed record SessionSnapshot(
        Guid Id,
        Guid UserId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        string? Name,
        string Status,
        DateTimeOffset StartedAt,
        DateTimeOffset? CompletedAt,
        DateTimeOffset? CancelledAt,
        bool RemindersEnabled,
        Guid? CurrentCalculationId,
        Guid? BoilStepId,
        string? InternalNotes,
        string? PublicNotes,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion,
        DateTimeOffset? ArchivedAt
    );

    internal sealed record OperationSnapshot(
        Guid Id,
        Guid UserId,
        string Kind,
        string IdempotencyKey,
        string RequestHash,
        string Status,
        Guid? SourceMessageId,
        Guid? TargetPlanId,
        Guid? TargetSessionId,
        Guid? CandidateRecipeVersionId,
        Guid? CandidateMeasurementRevisionId,
        Guid? CandidateUsageRevisionId,
        DateTimeOffset? ExpiresAt,
        DateTimeOffset? CommittedAt,
        string? ConfirmedPreviewHash,
        DateTimeOffset? ConfirmedAt,
        Guid? ConfirmationSourceMessageId,
        string? ConfirmationCallbackDigestHex,
        string? ErrorCode,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    internal sealed record AuditSnapshot(
        Guid Id,
        Guid UserId,
        Guid OperationId,
        string EntityKind,
        Guid EntityId,
        string Action,
        string? DetailsJson,
        DateTimeOffset CreatedAt
    );

    internal sealed record EventSnapshot(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid OperationId,
        string Kind,
        DateTimeOffset? OccurredAt,
        string Description,
        Guid? StepId,
        Guid? UsageId,
        Guid? MeasurementId,
        string? MetadataJson,
        DateTimeOffset CreatedAt
    );

    internal sealed record CalculationSnapshot(
        Guid Id,
        Guid UserId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        Guid? BrewSessionId,
        string Scope,
        long PlanVersion,
        long? SessionVersion,
        Guid? CalculationPolicyId,
        string EngineVersion,
        string? IbuMethod,
        string? IbuFormulaVersion,
        string? AbvMethod,
        string? AbvFormulaVersion,
        decimal? EffectiveEfficiencyPercent,
        string? EffectiveEfficiencyBasis,
        string EfficiencySource,
        decimal? PreBoilMl,
        decimal? PostBoilMl,
        decimal? IntoFermenterMl,
        decimal? PackagedMl,
        decimal? PredictedIntoFermenterMl,
        decimal? Ibu,
        decimal? ColorEbc,
        decimal? OgBrix,
        decimal? FgBrix,
        decimal? AbvPercent,
        string[] MissingInputCodes,
        DateTimeOffset CreatedAt,
        Guid? BoilStepId,
        long? BoilStepVersion,
        string? BoilStepStatus,
        DateTimeOffset? BoilStartedAt,
        DateTimeOffset? BoilEndedAt
    );

    internal sealed record CalculationMeasurementInputSnapshot(
        Guid Id,
        Guid UserId,
        Guid CalculationId,
        Guid BrewSessionId,
        Guid MeasurementRevisionId,
        Guid? CorrectionId,
        DateTimeOffset CreatedAt,
        string? Role
    );

    internal sealed record CalculationUsageInputSnapshot(
        Guid Id,
        Guid UserId,
        Guid CalculationId,
        Guid BrewSessionId,
        Guid UsageRevisionId,
        DateTimeOffset CreatedAt,
        Guid? CanonicalAtCalculationId,
        Guid? IngredientReferenceId,
        decimal? EffectiveExtractAsIsPercent,
        string EffectiveExtractAsIsPercentSource,
        decimal? EffectiveAlphaAcidPercent,
        string EffectiveAlphaAcidPercentSource,
        decimal? EffectiveColorEbc,
        string EffectiveColorEbcSource
    );

    internal sealed record MeasurementCorrectionSnapshot(
        Guid Id,
        Guid UserId,
        Guid MeasurementRevisionId,
        Guid BrewSessionId,
        Guid? OriginalExtractRevisionId,
        string FormulaKey,
        string FormulaVersion,
        decimal? CorrectedValue,
        string? CorrectedUnit,
        decimal? OriginalExtractBrix,
        string State,
        string? UnavailableReason,
        DateTimeOffset CreatedAt
    );

    internal sealed record SelectionSnapshot(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        string Role,
        Guid MeasurementId,
        Guid OperationId,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        long ConcurrencyVersion
    );

    // Holds fresh scalar value copies read directly from live session lists
    // with no references to committedSnapshot, mutable rows, byte[]/string[], or JsonDocuments.
    internal sealed record VisibleStateSnapshot(
        SessionSnapshot[] Sessions,
        OperationSnapshot[] Operations,
        AuditSnapshot[] Audits,
        EventSnapshot[] Events,
        CalculationSnapshot[] Calculations,
        CalculationMeasurementInputSnapshot[] CalculationMeasurementInputs,
        CalculationUsageInputSnapshot[] CalculationUsageInputs,
        MeasurementCorrectionSnapshot[] MeasurementCorrections,
        SelectionSnapshot[] Selections
    );

    public static VisibleStateSnapshot Capture(BrewSessionBoilStepTestSession session) =>
        new(
            Sessions: session
                .Sessions.Select(s => new SessionSnapshot(
                    s.Id,
                    s.UserId,
                    s.BrewPlanId,
                    s.PlanRevisionId,
                    s.Name,
                    s.Status,
                    s.StartedAt,
                    s.CompletedAt,
                    s.CancelledAt,
                    s.RemindersEnabled,
                    s.CurrentCalculationId,
                    s.BoilStepId,
                    s.InternalNotes,
                    s.PublicNotes,
                    s.CreatedAt,
                    s.UpdatedAt,
                    s.ConcurrencyVersion,
                    s.ArchivedAt
                ))
                .ToArray(),
            Operations: session
                .Operations.Select(o => new OperationSnapshot(
                    o.Id,
                    o.UserId,
                    o.Kind,
                    o.IdempotencyKey,
                    o.RequestHash,
                    o.Status,
                    o.SourceMessageId,
                    o.TargetPlanId,
                    o.TargetSessionId,
                    o.CandidateRecipeVersionId,
                    o.CandidateMeasurementRevisionId,
                    o.CandidateUsageRevisionId,
                    o.ExpiresAt,
                    o.CommittedAt,
                    o.ConfirmedPreviewHash,
                    o.ConfirmedAt,
                    o.ConfirmationSourceMessageId,
                    o.ConfirmationCallbackDigest is null
                        ? null
                        : Convert.ToHexString(o.ConfirmationCallbackDigest),
                    o.ErrorCode,
                    o.CreatedAt,
                    o.UpdatedAt,
                    o.ConcurrencyVersion
                ))
                .ToArray(),
            Audits: session
                .Audits.Select(a => new AuditSnapshot(
                    a.Id,
                    a.UserId,
                    a.OperationId,
                    a.EntityKind,
                    a.EntityId,
                    a.Action,
                    a.Details?.RootElement.GetRawText(),
                    a.CreatedAt
                ))
                .ToArray(),
            Events: session
                .Events.Select(e => new EventSnapshot(
                    e.Id,
                    e.UserId,
                    e.BrewSessionId,
                    e.OperationId,
                    e.Kind,
                    e.OccurredAt,
                    e.Description,
                    e.StepId,
                    e.UsageId,
                    e.MeasurementId,
                    e.Metadata?.RootElement.GetRawText(),
                    e.CreatedAt
                ))
                .ToArray(),
            Calculations: session
                .Calculations.Select(c => new CalculationSnapshot(
                    c.Id,
                    c.UserId,
                    c.BrewPlanId,
                    c.PlanRevisionId,
                    c.BrewSessionId,
                    c.Scope,
                    c.PlanVersion,
                    c.SessionVersion,
                    c.CalculationPolicyId,
                    c.EngineVersion,
                    c.IbuMethod,
                    c.IbuFormulaVersion,
                    c.AbvMethod,
                    c.AbvFormulaVersion,
                    c.EffectiveEfficiencyPercent,
                    c.EffectiveEfficiencyBasis,
                    c.EfficiencySource,
                    c.PreBoilMl,
                    c.PostBoilMl,
                    c.IntoFermenterMl,
                    c.PackagedMl,
                    c.PredictedIntoFermenterMl,
                    c.Ibu,
                    c.ColorEbc,
                    c.OgBrix,
                    c.FgBrix,
                    c.AbvPercent,
                    [.. c.MissingInputCodes],
                    c.CreatedAt,
                    c.BoilStepId,
                    c.BoilStepVersion,
                    c.BoilStepStatus,
                    c.BoilStartedAt,
                    c.BoilEndedAt
                ))
                .ToArray(),
            CalculationMeasurementInputs: session
                .CalculationMeasurementInputs.Select(mi => new CalculationMeasurementInputSnapshot(
                    mi.Id,
                    mi.UserId,
                    mi.CalculationId,
                    mi.BrewSessionId,
                    mi.MeasurementRevisionId,
                    mi.CorrectionId,
                    mi.CreatedAt,
                    mi.Role
                ))
                .ToArray(),
            CalculationUsageInputs: session
                .CalculationUsageInputs.Select(ui => new CalculationUsageInputSnapshot(
                    ui.Id,
                    ui.UserId,
                    ui.CalculationId,
                    ui.BrewSessionId,
                    ui.UsageRevisionId,
                    ui.CreatedAt,
                    ui.CanonicalAtCalculationId,
                    ui.IngredientReferenceId,
                    ui.EffectiveExtractAsIsPercent,
                    ui.EffectiveExtractAsIsPercentSource,
                    ui.EffectiveAlphaAcidPercent,
                    ui.EffectiveAlphaAcidPercentSource,
                    ui.EffectiveColorEbc,
                    ui.EffectiveColorEbcSource
                ))
                .ToArray(),
            MeasurementCorrections: session
                .MeasurementCorrections.Select(mc => new MeasurementCorrectionSnapshot(
                    mc.Id,
                    mc.UserId,
                    mc.MeasurementRevisionId,
                    mc.BrewSessionId,
                    mc.OriginalExtractRevisionId,
                    mc.FormulaKey,
                    mc.FormulaVersion,
                    mc.CorrectedValue,
                    mc.CorrectedUnit,
                    mc.OriginalExtractBrix,
                    mc.State,
                    mc.UnavailableReason,
                    mc.CreatedAt
                ))
                .ToArray(),
            Selections: session
                .Selections.Select(sel => new SelectionSnapshot(
                    sel.Id,
                    sel.UserId,
                    sel.BrewSessionId,
                    sel.Role,
                    sel.MeasurementId,
                    sel.OperationId,
                    sel.CreatedAt,
                    sel.UpdatedAt,
                    sel.ConcurrencyVersion
                ))
                .ToArray()
        );

    public static void AssertEqual(VisibleStateSnapshot expected, VisibleStateSnapshot actual)
    {
        Assert.Equal(expected.Sessions, actual.Sessions);
        Assert.Equal(expected.Operations, actual.Operations);
        Assert.Equal(expected.Audits, actual.Audits);
        Assert.Equal(expected.Events, actual.Events);
        Assert.Equal(expected.Calculations.Length, actual.Calculations.Length);
        for (var i = 0; i < expected.Calculations.Length; i++)
        {
            var e = expected.Calculations[i];
            var a = actual.Calculations[i];
            Assert.Equal(e with { MissingInputCodes = [] }, a with { MissingInputCodes = [] });
            Assert.Equal(e.MissingInputCodes, a.MissingInputCodes);
        }

        Assert.Equal(expected.CalculationMeasurementInputs, actual.CalculationMeasurementInputs);
        Assert.Equal(expected.CalculationUsageInputs, actual.CalculationUsageInputs);
        Assert.Equal(expected.MeasurementCorrections, actual.MeasurementCorrections);
        Assert.Equal(expected.Selections, actual.Selections);
    }

    public static SeededInputs SeedMatchingCalculationInputs(BrewSessionBoilStepTestSession session)
    {
        var og = SeedSelectedDensity(session, "OG", "PostBoil", "BeforeAlcohol", 1.050m);
        var fg = SeedSelectedDensity(session, "FG", "Fermentation", "AlcoholPresent", 1.010m);
        var preBoil = SeedSelectedDensity(
            session,
            "PreBoilGravity",
            "PreBoil",
            "BeforeAlcohol",
            1.050m
        );
        var volume = SeedSelectedPostBoilVolume(session, 20m);

        var usageId = Guid.NewGuid();
        var usageRevId = Guid.NewGuid();
        session.Usages.Add(
            new BrewIngredientUsageRow
            {
                Id = usageId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                BrewPlanId = PlanId,
                PlanRevisionId = PlanRevisionId,
                CurrentRevisionId = usageRevId,
                CreatedAt = BaseNow.AddHours(-3),
                UpdatedAt = BaseNow.AddHours(-3),
                ConcurrencyVersion = 1L,
            }
        );
        session.UsageRevisions.Add(
            new BrewUsageRevisionRow
            {
                Id = usageRevId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                UsageId = usageId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                IsVoid = false,
                IngredientKind = "Hop",
                OriginalName = "Cascade",
                Amount = 30m,
                Unit = "g",
                Form = "WholeLeaf",
                AlphaAcidPercent = 12m,
                OccurredAt = BaseNow.AddHours(-3),
                CreatedAt = BaseNow.AddHours(-3),
            }
        );

        var expectedMeasurements = new[] { og, fg, preBoil, volume }
            .OrderBy(x => x.Role, StringComparer.Ordinal)
            .ToArray();
        return new SeededInputs(expectedMeasurements, usageRevId);
    }

    private static (string Role, Guid RevisionId) SeedSelectedDensity(
        BrewSessionBoilStepTestSession session,
        string role,
        string stage,
        string context,
        decimal sg
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                Kind = "Density",
                CurrentRevisionId = rId,
                CreatedAt = BaseNow.AddHours(-2),
                UpdatedAt = BaseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = OwnerId,
                MeasurementId = mId,
                BrewSessionId = SessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = sg,
                RawUnit = "SG",
                Stage = stage,
                Method = "Hydrometer",
                TemperatureC = 20m,
                CalibrationTemperatureC = 20m,
                ObservedOn = DateOnly.FromDateTime(BaseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = context,
                IsVoid = false,
                CreatedAt = BaseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = OwnerId,
                BrewSessionId = SessionId,
                Role = role,
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = BaseNow.AddHours(-2),
                UpdatedAt = BaseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        return (role, rId);
    }

    private static (string Role, Guid RevisionId) SeedSelectedPostBoilVolume(
        BrewSessionBoilStepTestSession session,
        decimal liters
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        session.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = mId,
                UserId = OwnerId,
                BrewSessionId = SessionId,
                Kind = "Volume",
                CurrentRevisionId = rId,
                CreatedAt = BaseNow.AddHours(-2),
                UpdatedAt = BaseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        session.MeasurementRevisions.Add(
            new MeasurementRevisionRow
            {
                Id = rId,
                UserId = OwnerId,
                MeasurementId = mId,
                BrewSessionId = SessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = liters,
                RawUnit = "L",
                Stage = "PostBoil",
                Method = "Volumetric",
                ObservedOn = DateOnly.FromDateTime(BaseNow.UtcDateTime),
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "Unknown",
                IsVoid = false,
                CreatedAt = BaseNow.AddHours(-2),
            }
        );
        session.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = OwnerId,
                BrewSessionId = SessionId,
                Role = "PostBoilVolume",
                MeasurementId = mId,
                OperationId = Guid.NewGuid(),
                CreatedAt = BaseNow.AddHours(-2),
                UpdatedAt = BaseNow.AddHours(-2),
                ConcurrencyVersion = 1L,
            }
        );
        return ("PostBoilVolume", rId);
    }
}
