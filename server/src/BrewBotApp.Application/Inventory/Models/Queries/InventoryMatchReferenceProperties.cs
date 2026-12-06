namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryMatchReferenceProperties(
    decimal? AlphaAcidPercent = null,
    string? Form = null,
    decimal? ExtractPercent = null,
    string? ExtractBasis = null,
    decimal? MoisturePercent = null,
    decimal? ColorEbc = null,
    decimal? ConcentrationPercent = null,
    string? ConcentrationBasis = null,
    decimal? DensityGPerMl = null,
    string? GrainState = null,
    TimeSpan? BoilTime = null,
    decimal? BatchVolumeMl = null,
    decimal? BoilGravitySg = null
);
