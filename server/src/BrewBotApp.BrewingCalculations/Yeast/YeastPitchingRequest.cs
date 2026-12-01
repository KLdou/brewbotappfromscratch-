namespace BrewBotApp.BrewingCalculations.Yeast;

public sealed record YeastPitchingRequest(
    decimal WortVolumeMl,
    decimal? OriginalGravitySg = null,
    decimal? OriginalGravityBrix = null,
    decimal? PitchRateMillionCellsPerMlPerPlato = null,
    YeastStylePreset? StylePreset = null,
    decimal? DryYeastCellsPerGramBillion = null,
    decimal? DryYeastPackMassG = null,
    decimal? LiquidPackInitialCellsBillion = null,
    decimal? LiquidYeastAgeDays = null
);
