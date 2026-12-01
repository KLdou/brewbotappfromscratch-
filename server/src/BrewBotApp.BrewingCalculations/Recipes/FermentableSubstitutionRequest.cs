namespace BrewBotApp.BrewingCalculations.Recipes;

public sealed record FermentableSubstitutionRequest(
    decimal OriginalMassG,
    decimal? OriginalExtractPercent,
    ExtractBasis? OriginalExtractBasis,
    decimal? OriginalMoisturePercent,
    decimal? ReplacementExtractPercent,
    ExtractBasis? ReplacementExtractBasis,
    decimal? ReplacementMoisturePercent,
    bool OriginalAffectedByMashEfficiency = true,
    bool ReplacementAffectedByMashEfficiency = true,
    decimal? EfficiencyPercent = null
);
