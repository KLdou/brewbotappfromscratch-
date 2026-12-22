using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultReadRepository
{
    private static BrewActualResultSummary MapSummary(
        CalculationSummaryProjection row,
        Guid sessionId,
        bool isCurrent
    ) =>
        new(
            row.Id,
            row.BrewSessionId ?? sessionId,
            row.BrewPlanId,
            row.PlanRevisionId,
            row.PlanVersion,
            row.SessionVersion,
            row.CalculationPolicyId,
            isCurrent,
            row.CreatedAt,
            row.EngineVersion,
            row.AbvPercent,
            row.AbvMethod,
            row.AbvFormulaVersion,
            row.Ibu,
            row.IbuMethod,
            row.IbuFormulaVersion,
            row.ColorEbc,
            row.OgBrix,
            row.FgBrix,
            row.PreBoilMl,
            row.PostBoilMl,
            row.IntoFermenterMl,
            row.PackagedMl,
            row.PredictedIntoFermenterMl,
            row.EffectiveEfficiencyPercent,
            row.EffectiveEfficiencyBasis,
            row.EfficiencySource,
            row.MissingInputCodes ?? []
        );

    private static BrewActualResultDetails MapDetails(
        CalculationDetailProjection row,
        bool isCurrent,
        IReadOnlyList<BrewActualResultMeasurementDetails> measurementInputs,
        IReadOnlyList<BrewActualResultUsageDetails> usageInputs
    ) =>
        new(
            row.Id,
            row.BrewSessionId!.Value,
            row.BrewPlanId,
            row.PlanRevisionId,
            row.PlanVersion,
            row.SessionVersion,
            row.CalculationPolicyId,
            isCurrent,
            row.CreatedAt,
            row.EngineVersion,
            row.AbvPercent,
            row.AbvMethod,
            row.AbvFormulaVersion,
            row.Ibu,
            row.IbuMethod,
            row.IbuFormulaVersion,
            row.ColorEbc,
            row.OgBrix,
            row.FgBrix,
            row.PreBoilMl,
            row.PostBoilMl,
            row.IntoFermenterMl,
            row.PackagedMl,
            row.PredictedIntoFermenterMl,
            row.EffectiveEfficiencyPercent,
            row.EffectiveEfficiencyBasis,
            row.EfficiencySource,
            row.BoilStepId,
            row.BoilStepVersion,
            row.BoilStepStatus,
            row.BoilStartedAt,
            row.BoilEndedAt,
            row.MissingInputCodes ?? [],
            measurementInputs,
            usageInputs
        );

    private sealed class SessionPointerProjection
    {
        public Guid Id { get; init; }
        public Guid UserId { get; init; }
        public Guid BrewPlanId { get; init; }
        public Guid PlanRevisionId { get; init; }
        public Guid? CurrentCalculationId { get; init; }
    }

    private sealed class CalculationSummaryProjection
    {
        public Guid Id { get; init; }
        public Guid? BrewSessionId { get; init; }
        public Guid BrewPlanId { get; init; }
        public Guid PlanRevisionId { get; init; }
        public long PlanVersion { get; init; }
        public long? SessionVersion { get; init; }
        public Guid? CalculationPolicyId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public string EngineVersion { get; init; } = null!;
        public decimal? AbvPercent { get; init; }
        public string? AbvMethod { get; init; }
        public string? AbvFormulaVersion { get; init; }
        public decimal? Ibu { get; init; }
        public string? IbuMethod { get; init; }
        public string? IbuFormulaVersion { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? OgBrix { get; init; }
        public decimal? FgBrix { get; init; }
        public decimal? PreBoilMl { get; init; }
        public decimal? PostBoilMl { get; init; }
        public decimal? IntoFermenterMl { get; init; }
        public decimal? PackagedMl { get; init; }
        public decimal? PredictedIntoFermenterMl { get; init; }
        public decimal? EffectiveEfficiencyPercent { get; init; }
        public string? EffectiveEfficiencyBasis { get; init; }
        public string EfficiencySource { get; init; } = null!;
        public string[]? MissingInputCodes { get; init; }
    }

    private sealed class CalculationDetailProjection
    {
        public Guid Id { get; init; }
        public Guid UserId { get; init; }
        public Guid? BrewSessionId { get; init; }
        public Guid BrewPlanId { get; init; }
        public Guid PlanRevisionId { get; init; }
        public string Scope { get; init; } = null!;
        public long PlanVersion { get; init; }
        public long? SessionVersion { get; init; }
        public Guid? CalculationPolicyId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public string EngineVersion { get; init; } = null!;
        public decimal? AbvPercent { get; init; }
        public string? AbvMethod { get; init; }
        public string? AbvFormulaVersion { get; init; }
        public decimal? Ibu { get; init; }
        public string? IbuMethod { get; init; }
        public string? IbuFormulaVersion { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? OgBrix { get; init; }
        public decimal? FgBrix { get; init; }
        public decimal? PreBoilMl { get; init; }
        public decimal? PostBoilMl { get; init; }
        public decimal? IntoFermenterMl { get; init; }
        public decimal? PackagedMl { get; init; }
        public decimal? PredictedIntoFermenterMl { get; init; }
        public decimal? EffectiveEfficiencyPercent { get; init; }
        public string? EffectiveEfficiencyBasis { get; init; }
        public string EfficiencySource { get; init; } = null!;
        public Guid? BoilStepId { get; init; }
        public long? BoilStepVersion { get; init; }
        public string? BoilStepStatus { get; init; }
        public DateTimeOffset? BoilStartedAt { get; init; }
        public DateTimeOffset? BoilEndedAt { get; init; }
        public string[]? MissingInputCodes { get; init; }
    }

    private sealed class CalculationDetailWithSessionProjection
    {
        public Guid SessionId { get; init; }
        public Guid? SessionCurrentCalculationId { get; init; }
        public CalculationDetailProjection Calculation { get; init; } = null!;
    }

    private sealed class MeasurementInputProjection
    {
        public Guid InputId { get; init; }
        public Guid InputOwnerId { get; init; }
        public Guid InputSessionId { get; init; }
        public Guid InputCalculationId { get; init; }
        public string? Role { get; init; }
        public Guid MeasurementRevisionId { get; init; }
        public Guid? CorrectionId { get; init; }
        public MeasurementInputRevisionProjection? Revision { get; init; }
        public MeasurementInputCorrectionProjection? Correction { get; init; }
    }

    private sealed class MeasurementInputRevisionProjection
    {
        public Guid Id { get; init; }
        public Guid UserId { get; init; }
        public Guid BrewSessionId { get; init; }
        public Guid MeasurementId { get; init; }
        public int RevisionNumber { get; init; }
        public decimal RawValue { get; init; }
        public string RawUnit { get; init; } = null!;
        public string Stage { get; init; } = null!;
        public Guid? StepId { get; init; }
        public string Method { get; init; } = null!;
        public Guid? DeviceId { get; init; }
        public string? DeviceNameSnapshot { get; init; }
        public decimal? TemperatureC { get; init; }
        public DateOnly ObservedOn { get; init; }
        public DateTimeOffset? ObservedAt { get; init; }
        public string ObservedTimeZone { get; init; } = null!;
        public string TimePrecision { get; init; } = null!;
        public string FermentationContext { get; init; } = null!;
        public decimal? InstrumentOffset { get; init; }
        public string? InstrumentOffsetUnit { get; init; }
        public decimal? CalibrationTemperatureC { get; init; }
        public decimal? WortCorrectionFactor { get; init; }
        public bool IsVoid { get; init; }
        public string? Notes { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class MeasurementInputCorrectionProjection
    {
        public Guid Id { get; init; }
        public Guid UserId { get; init; }
        public Guid BrewSessionId { get; init; }
        public Guid MeasurementRevisionId { get; init; }
        public string FormulaKey { get; init; } = null!;
        public string FormulaVersion { get; init; } = null!;
        public string State { get; init; } = null!;
        public decimal? CorrectedValue { get; init; }
        public string? CorrectedUnit { get; init; }
        public Guid? OriginalExtractRevisionId { get; init; }
        public decimal? OriginalExtractBrix { get; init; }
        public string? UnavailableReason { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed class UsageInputProjection
    {
        public Guid InputId { get; init; }
        public Guid InputOwnerId { get; init; }
        public Guid InputSessionId { get; init; }
        public Guid InputCalculationId { get; init; }
        public Guid UsageRevisionId { get; init; }
        public Guid? CanonicalAtCalculationId { get; init; }
        public Guid? IngredientReferenceId { get; init; }
        public decimal? EffectiveExtractAsIsPercent { get; init; }
        public string EffectiveExtractAsIsPercentSource { get; init; } = null!;
        public decimal? EffectiveAlphaAcidPercent { get; init; }
        public string EffectiveAlphaAcidPercentSource { get; init; } = null!;
        public decimal? EffectiveColorEbc { get; init; }
        public string EffectiveColorEbcSource { get; init; } = null!;
        public UsageInputRevisionProjection? Revision { get; init; }
    }

    private sealed class UsageInputRevisionProjection
    {
        public Guid Id { get; init; }
        public Guid UserId { get; init; }
        public Guid BrewSessionId { get; init; }
        public Guid UsageId { get; init; }
        public int RevisionNumber { get; init; }
        public string OriginalName { get; init; } = null!;
        public Guid? CanonicalAtUseId { get; init; }
        public decimal Amount { get; init; }
        public string Unit { get; init; } = null!;
        public string? IngredientKind { get; init; }
        public string? ManufacturerName { get; init; }
        public string? CountryOfOrigin { get; init; }
        public string? Form { get; init; }
        public int? CropYear { get; init; }
        public decimal? AlphaAcidPercent { get; init; }
        public decimal? ColorEbc { get; init; }
        public decimal? ExtractPercent { get; init; }
        public string? ExtractBasis { get; init; }
        public decimal? MoisturePercent { get; init; }
        public decimal? ConcentrationPercent { get; init; }
        public string? ConcentrationBasis { get; init; }
        public decimal? DensityGPerMl { get; init; }
        public string? GrainState { get; init; }
        public DateTimeOffset? OccurredAt { get; init; }
        public bool IsVoid { get; init; }
        public string? Notes { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private sealed record InputsLoadResult(
        QueryError? Error,
        IReadOnlyList<BrewActualResultMeasurementDetails>? MeasurementInputs,
        IReadOnlyList<BrewActualResultUsageDetails>? UsageInputs
    )
    {
        public static InputsLoadResult Ok(
            IReadOnlyList<BrewActualResultMeasurementDetails> measurementInputs,
            IReadOnlyList<BrewActualResultUsageDetails> usageInputs
        ) => new(null, measurementInputs, usageInputs);

        public static InputsLoadResult Fail(QueryError error) => new(error, null, null);
    }
}
