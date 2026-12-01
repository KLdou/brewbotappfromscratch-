namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record EquipmentProfile(
    decimal? MinimumWorkingMl = null,
    decimal? RecommendedWorkingMl = null,
    decimal? MaximumWorkingMl = null,
    decimal? MaximumMashTunMl = null,
    decimal? MaximumFermentationMl = null
);
