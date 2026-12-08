namespace BrewBotApp.Application.Equipment.Models.Commands;

public sealed record PreparedCreateEquipment(
    string IdempotencyKey,
    string RequestHash,
    string Kind,
    string Name,
    string OperationalStatus,
    string? StatusNote,
    decimal? CapacityMl,
    decimal? WorkingMinMl,
    decimal? WorkingRecommendedMl,
    decimal? WorkingMaxMl,
    decimal? FermentationMaxMl,
    decimal? BoilOffMlPerHour,
    string? Notes,
    IReadOnlyList<int> PowerWatts
);
