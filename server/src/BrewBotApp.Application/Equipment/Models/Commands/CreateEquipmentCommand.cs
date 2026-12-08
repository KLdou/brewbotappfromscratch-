namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record CreateEquipmentCommand(
    string IdempotencyKey,
    string Kind,
    string Name,
    string? OperationalStatus = null,
    string? StatusNote = null,
    decimal? CapacityMl = null,
    decimal? WorkingMinMl = null,
    decimal? WorkingRecommendedMl = null,
    decimal? WorkingMaxMl = null,
    decimal? FermentationMaxMl = null,
    decimal? BoilOffMlPerHour = null,
    string? Notes = null,
    IReadOnlyList<int>? PowerWatts = null
);
