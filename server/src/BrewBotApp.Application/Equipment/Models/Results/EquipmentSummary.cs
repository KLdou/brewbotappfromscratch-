namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentSummary(
    Guid EquipmentId,
    string Kind,
    string Name,
    string OperationalStatus,
    string? StatusNote,
    decimal? CapacityMl,
    decimal? WorkingMinMl,
    decimal? WorkingRecommendedMl,
    decimal? WorkingMaxMl,
    decimal? FermentationMaxMl,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ArchivedAt
);
