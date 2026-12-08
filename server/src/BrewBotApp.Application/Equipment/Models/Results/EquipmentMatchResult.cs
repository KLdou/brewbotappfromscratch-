using BrewBotApp.Application.Equipment.Models.Queries;

namespace BrewBotApp.Application.Equipment.Models.Results;

public sealed record EquipmentMatchResult(
    EquipmentMatchQuery Query,
    IReadOnlyList<EquipmentMatchCandidate> Candidates
);
