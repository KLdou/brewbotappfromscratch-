namespace BrewBotApp.Application.WaterChemistry.Models.Results;

public sealed record WaterSaltInventoryIssue(
    Guid InventoryItemId,
    string OriginalName,
    string Code,
    string Message
);
