namespace BrewBotApp.Application.Equipment.Models.Queries;

public sealed record EquipmentMatchQuery(
    string? Kind = null,
    decimal? MashTotalVolumeWithGrainMl = null,
    decimal? PreBoilMl = null,
    decimal? PostBoilHotMl = null,
    decimal? PostBoilMl = null,
    decimal? IntoFermenterMl = null,
    int? MinimumPowerWatts = null,
    bool IncludeUnserviceable = true
);
