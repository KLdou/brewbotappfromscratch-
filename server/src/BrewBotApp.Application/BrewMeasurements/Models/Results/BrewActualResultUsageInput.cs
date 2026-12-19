namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultUsageInput(
    Guid UsageId,
    Guid UsageRevisionId,
    Guid? CanonicalAtCalculationId,
    Guid? IngredientReferenceId,
    decimal? EffectiveExtractAsIsPercent,
    string EffectiveExtractAsIsPercentSource,
    decimal? EffectiveAlphaAcidPercent,
    string EffectiveAlphaAcidPercentSource,
    decimal? EffectiveColorEbc,
    string EffectiveColorEbcSource
);
