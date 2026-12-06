namespace BrewBotApp.Application.Inventory.Models.Commands;

public readonly record struct InventoryFieldPatch<T>(bool IsSpecified, T? Value)
{
    public static InventoryFieldPatch<T> Unchanged => default;

    public static InventoryFieldPatch<T> Clear => new(true, default);

    public static InventoryFieldPatch<T> Set(T value) => new(true, value);
}
