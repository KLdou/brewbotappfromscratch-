using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Equipment.Models.Queries;

public sealed record EquipmentMatchCandidateRecord(
    EquipmentSummary Equipment,
    decimal? BoilOffMlPerHour,
    IReadOnlyList<EquipmentPower> Powers,
    IReadOnlyList<EquipmentOccupancySummary> ActiveOccupancies
);
