namespace BrewBotApp.Application.WaterChemistry.Models.Commands;

public readonly record struct WaterProfileFieldPatch<T>(bool IsSpecified, T? Value)
{
    public static WaterProfileFieldPatch<T> Unchanged => default;

    public static WaterProfileFieldPatch<T> Clear => new(true, default);

    public static WaterProfileFieldPatch<T> Set(T value) => new(true, value);
}
