namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentMatchCandidate(
    EquipmentSummary Equipment,
    decimal? BoilOffMlPerHour,
    IReadOnlyList<EquipmentPower> Powers,
    IReadOnlyList<EquipmentOccupancySummary> ActiveOccupancies,
    EquipmentMatchSuitability Suitability,
    bool HasUnknownLimits,
    bool HasUnknownPower,
    IReadOnlyList<EquipmentMatchViolation> Violations,
    IReadOnlyList<string> Warnings
);
