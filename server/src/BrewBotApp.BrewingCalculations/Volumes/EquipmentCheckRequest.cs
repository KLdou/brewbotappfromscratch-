namespace BrewBotApp.BrewingCalculations.Volumes;

public sealed record EquipmentCheckRequest(
    EquipmentProfile Equipment,
    decimal? MashTotalVolumeWithGrainMl = null,
    decimal? PreBoilMl = null,
    decimal? PostBoilHotMl = null,
    decimal? PostBoilMl = null,
    decimal? IntoFermenterMl = null
);
