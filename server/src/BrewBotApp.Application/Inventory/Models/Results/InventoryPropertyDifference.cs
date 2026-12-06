namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventoryPropertyDifference(
    string PropertyName,
    string? ReferenceValue,
    string? CandidateValue,
    bool IsUnknownOnReference,
    bool IsUnknownOnCandidate
);
