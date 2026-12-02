namespace BrewBotApp.Application.Common.Commands;

public sealed class CommandResult<T>
    where T : class
{
    private CommandResult(T value)
    {
        this.Value = value;
    }

    private CommandResult(CommandError error)
    {
        this.Error = error;
    }

    public T? Value { get; }
    public CommandError? Error { get; }
    public bool IsSuccess => this.Error is null;

    public static CommandResult<T> Success(T value) =>
        new(value ?? throw new ArgumentNullException(nameof(value)));

    public static CommandResult<T> Failure(CommandError error) =>
        new(error ?? throw new ArgumentNullException(nameof(error)));
}
