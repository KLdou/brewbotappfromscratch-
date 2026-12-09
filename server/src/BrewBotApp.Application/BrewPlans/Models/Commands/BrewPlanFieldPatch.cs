namespace BrewBotApp.Application.BrewPlans.Models.Commands;

public readonly record struct BrewPlanFieldPatch<T>(bool IsSpecified, T? Value)
{
    public static BrewPlanFieldPatch<T> Unchanged => default;

    public static BrewPlanFieldPatch<T> Clear => new(true, default);

    public static BrewPlanFieldPatch<T> Set(T value) => new(true, value);
}
