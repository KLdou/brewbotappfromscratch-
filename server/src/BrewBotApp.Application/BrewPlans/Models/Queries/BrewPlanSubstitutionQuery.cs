namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanSubstitutionQuery(
    Guid BrewPlanId,
    Guid PlanIngredientId,
    Guid? RevisionId = null,
    Guid? ReplacementPackageId = null,
    Guid? ReplacementCanonicalIngredientId = null,
    string? ReplacementName = null,
    decimal? ReplacementAlphaAcidPercent = null,
    decimal? ReplacementExtractPercent = null,
    string? ReplacementExtractBasis = null,
    decimal? ReplacementMoisturePercent = null,
    decimal? ReplacementColorEbc = null,
    string? ReplacementForm = null,
    int? ReplacementBoilTimeSeconds = null,
    bool UseReferenceExtractFallback = false
);
