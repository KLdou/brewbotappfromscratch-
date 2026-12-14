namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionUsageRevisionSummary(
    Guid RevisionId,
    int RevisionNumber,
    Guid OperationId,
    string OriginalName,
    Guid? CanonicalAtUseId,
    decimal Amount,
    string Unit,
    string? IngredientKind,
    bool IsVoid,
    DateTimeOffset? OccurredAt,
    string? Notes,
    DateTimeOffset CreatedAt
);
