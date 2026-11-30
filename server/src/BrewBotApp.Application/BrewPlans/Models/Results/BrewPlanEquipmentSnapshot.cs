namespace BrewBotApp.Application.BrewPlans.Models.Results;

public sealed record BrewPlanEquipmentSnapshot(
    Guid LinkId,
    Guid EquipmentId,
    Guid? PowerId,
    string Role,
    string NameSnapshot,
    decimal? CapacityMl,
    decimal? WorkingMinMl,
    decimal? WorkingMaxMl,
    decimal? FermentationMaxMl,
    int? Watts,
    decimal? HeatingCPerSecond,
    decimal? BoilOffMlPerHour,
    DateTimeOffset CreatedAt
);
