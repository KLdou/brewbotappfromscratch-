namespace BrewBotApp.Application.Equipment.Models.Commands;

public readonly record struct EquipmentFieldPatch<T>(bool IsSpecified, T? Value)
{
    public static EquipmentFieldPatch<T> Unchanged => default;

    public static EquipmentFieldPatch<T> Clear => new(true, default);

    public static EquipmentFieldPatch<T> Set(T value) => new(true, value);
}
