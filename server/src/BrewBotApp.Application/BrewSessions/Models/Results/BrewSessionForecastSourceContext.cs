namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionForecastUsageInput(
    Guid UsageId,
    Guid RevisionId,
    Guid? PlanIngredientId,
    string OriginalName,
    Guid? CanonicalAtUseId,
    decimal Amount,
    string Unit,
    string? IngredientKind,
    string? Form,
    decimal? AlphaAcidPercent,
    decimal? ColorEbc,
    decimal? ExtractPercent,
    string? ExtractBasis,
    decimal? MoisturePercent,
    decimal? DensityGPerMl,
    decimal? ReferenceExtractPercent,
    string? ReferenceExtractBasis,
    decimal? ReferenceColorEbc,
    string? PlanStage,
    int? PlannedDurationSeconds,
    int? PlannedRelativeOffsetSeconds,
    decimal? PlannedWhirlpoolTemperatureC,
    int? PlannedTotalBoilDurationSeconds
);

public sealed record BrewSessionForecastSourceContext(
    Guid BrewSessionId,
    string Status,
    Guid BrewPlanId,
    Guid PlanRevisionId,
    string FrozenPlanNameSnapshot,
    decimal? TargetVolumeMl,
    string? TargetVolumeBasis,
    decimal? TargetOgBrix,
    decimal? TargetFgBrix,
    decimal? TargetIbu,
    decimal? TargetColorEbc,
    decimal? TargetAbvPercent,
    decimal? PlanEfficiencyPercent,
    string? PlanEfficiencyBasis,
    decimal? PlanKettleLossMl,
    decimal? YeastApparentAttenuationPercent,
    IReadOnlyList<BrewSessionForecastUsageInput> Usages
);
