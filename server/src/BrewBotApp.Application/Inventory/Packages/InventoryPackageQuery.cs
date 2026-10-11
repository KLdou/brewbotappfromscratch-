namespace BrewBotApp.Application.Inventory.Packages;

public sealed record InventoryPackageQuery(Guid PackageId, bool IncludeArchived = false);
