namespace BrewBotApp.Application.Inventory.Models.Queries;

public sealed record InventoryPackageQuery(Guid PackageId, bool IncludeArchived = false);
