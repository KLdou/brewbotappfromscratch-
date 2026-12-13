namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public readonly record struct BrewSessionFieldPatch<T>(bool IsSpecified, T? Value)
{
    public static BrewSessionFieldPatch<T> Unspecified => default;

    public static BrewSessionFieldPatch<T> Of(T? value) => new(true, value);
}
