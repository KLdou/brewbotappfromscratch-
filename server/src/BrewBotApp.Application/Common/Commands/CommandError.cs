namespace BrewBotApp.Application.Common.Commands;

public sealed record CommandError(CommandFailureKind Kind, string? Field = null);
