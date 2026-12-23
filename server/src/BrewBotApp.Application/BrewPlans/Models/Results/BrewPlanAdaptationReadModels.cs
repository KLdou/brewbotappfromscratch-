namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanSourceRecipeIngredientRead(
    Guid IngredientId,
    Guid? CanonicalIngredientId,
    string? CanonicalKind,
    string? CanonicalName,
    string? DeclaredIngredientKind,
    string OriginalName,
    decimal Amount,
    string Unit,
    int Position,
    string Stage,
    string? ManufacturerName,
    string? CountryOfOrigin,
    string? Form,
    int? CropYear,
    decimal? AlphaAcidPercent,
    decimal? ColorEbc,
    decimal? ExtractPercent,
    string? ExtractBasis,
    decimal? MoisturePercent,
    decimal? ConcentrationPercent,
    string? ConcentrationBasis,
    decimal? DensityGPerMl,
    string? GrainState
);

public sealed record BrewPlanSourceRecipeStepRead(
    Guid StepId,
    Guid? ParentStepId,
    Guid? IngredientId,
    string Kind,
    int Position,
    string Name,
    string? Description,
    int? DurationSeconds,
    int? RelativeOffsetSeconds,
    decimal? TemperatureMinC,
    decimal? TemperatureMaxC,
    decimal? PhMin,
    decimal? PhMax,
    string? ExpectedMeasurement
);

public sealed record BrewPlanSourceRecipeVersionRead(
    Guid RecipeId,
    Guid RecipeVersionId,
    int RevisionNumber,
    string RecipeName,
    string VersionNameSnapshot,
    bool IsRecipeArchived,
    DateTimeOffset? AcceptedAt,
    Guid? BeerStyleId,
    Guid? CalculationPolicyId,
    decimal? TargetVolumeMl,
    string? TargetVolumeBasis,
    decimal? TargetOgBrix,
    decimal? TargetFgBrix,
    decimal? TargetAbvPercent,
    decimal? TargetIbu,
    decimal? TargetColorEbc,
    decimal? EfficiencyPercent,
    string? EfficiencyBasis,
    IReadOnlyList<BrewPlanSourceRecipeIngredientRead> Ingredients,
    IReadOnlyList<BrewPlanSourceRecipeStepRead> Steps
);

public sealed record BrewPlanCalculationPolicyRead(
    Guid CalculationPolicyId,
    string Key,
    int RevisionNumber,
    decimal? InitialEfficiencyPercent,
    string? EfficiencyBasis,
    string? IbuMethod
);

public sealed record BrewPlanEquipmentOccupancyRead(
    Guid BrewSessionId,
    string? BrewSessionName,
    Guid BrewPlanId
);

public sealed record BrewPlanEquipmentPowerRead(
    Guid PowerId,
    int Watts,
    decimal? HeatingCPerSecond
);

public sealed record BrewPlanEquipmentCandidateRead(
    Guid EquipmentId,
    string Kind,
    string Name,
    string OperationalStatus,
    string? StatusNote,
    decimal? CapacityMl,
    decimal? WorkingMinMl,
    decimal? WorkingRecommendedMl,
    decimal? WorkingMaxMl,
    decimal? FermentationMaxMl,
    decimal? BoilOffMlPerHour,
    bool IsArchived,
    IReadOnlyList<BrewPlanEquipmentPowerRead> Powers,
    IReadOnlyList<BrewPlanEquipmentOccupancyRead> ActiveOccupancies
);

public sealed record BrewPlanWaterProfileSummaryRead(
    Guid WaterProfileId,
    string Name,
    bool IsArchived,
    decimal? CaPpm,
    decimal? MgPpm,
    decimal? NaPpm,
    decimal? ClPpm,
    decimal? So4Ppm,
    decimal? Hco3Ppm,
    decimal? Ph
);

public sealed record BrewPlanCanonicalStockPoolRead(
    Guid CanonicalIngredientId,
    string Unit,
    decimal TotalPhysicalAmount,
    decimal ReservedAmount
);

public sealed record BrewPlanSubstitutionTargetRead(
    Guid BrewPlanId,
    Guid RevisionId,
    string PlanStatus,
    decimal? TargetVolumeMl,
    string? TargetVolumeBasis,
    decimal? TargetOgBrix,
    decimal? EfficiencyPercent,
    BrewPlanIngredient Ingredient,
    int? LinkedBoilTimeSeconds
);

public sealed record BrewPlanReplacementPackageRead(
    Guid PackageId,
    Guid? CanonicalIngredientId,
    string? CanonicalKind,
    string? CanonicalName,
    string OriginalName,
    decimal CurrentAmount,
    decimal ReservedByOtherPlansAmount,
    decimal FreeAmount,
    string InitialUnit,
    bool IsOpened,
    DateOnly? BestBeforeDate,
    string? ManufacturerName,
    string? CountryOfOrigin,
    string? Form,
    int? CropYear,
    decimal? AlphaAcidPercent,
    decimal? ColorEbc,
    decimal? ExtractPercent,
    string? ExtractBasis,
    decimal? MoisturePercent,
    decimal? ConcentrationPercent,
    string? ConcentrationBasis,
    decimal? DensityGPerMl,
    string? GrainState
);

public sealed record BrewPlanCanonicalReferenceRead(
    Guid CanonicalIngredientId,
    string Kind,
    string Name,
    bool IsActive,
    Guid? LatestReferenceId,
    string? ReferenceIngredientKind,
    string? Form,
    decimal? AlphaAcidPercent,
    decimal? ColorEbc,
    decimal? ExtractPercent,
    string? ExtractBasis,
    decimal? MoisturePercent
);
