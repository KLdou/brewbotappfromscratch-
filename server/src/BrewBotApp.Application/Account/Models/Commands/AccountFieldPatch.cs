namespace BrewBotApp.Application.Account.Models.Commands;

public readonly record struct AccountFieldPatch<T>(bool IsSpecified, T? Value)
{
    public static AccountFieldPatch<T> Unchanged => default;

    public static AccountFieldPatch<T> Clear => new(true, default);

    public static AccountFieldPatch<T> Set(T value) => new(true, value);
}
