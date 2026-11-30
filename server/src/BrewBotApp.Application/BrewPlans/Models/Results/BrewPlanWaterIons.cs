namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanWaterIons(
    decimal? CaPpm,
    decimal? MgPpm,
    decimal? NaPpm,
    decimal? ClPpm,
    decimal? So4Ppm,
    decimal? Hco3Ppm
);
