namespace BrewBotApp.Application.Inventory.Models.Results;

public sealed record InventorySubstitutionAdjustment(
    InventorySubstitutionAdjustmentStatus Status,
    decimal? AdjustedAmount,
    string Unit,
    decimal? MassRatio,
    string? FormulaKey,
    string? FormulaVersion,
    string? Reason,
    IReadOnlyList<string> Warnings
);
