namespace BrewBotApp.Application.Common.Queries;

public sealed record QueryError(QueryFailureKind Kind, string? Field = null);
