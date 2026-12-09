namespace BrewBotApp.Application.BrewPlans.Models.Queries;

public sealed record BrewPlanWaterSelectionPreviewInput(
    string Kind,
    Guid? WaterProfileId = null,
    string? SourceName = null,
    decimal? VolumeMl = null
);
