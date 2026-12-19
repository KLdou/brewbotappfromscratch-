namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultUsage(
    Guid UserId,
    Guid BrewSessionId,
    Guid UsageId,
    Guid CurrentRevisionId,
    Guid RevisionId,
    bool IsVoid,
    string? IngredientKind,
    Guid? CanonicalAtUseId,
    string OriginalName,
    decimal Amount,
    string Unit,
    string? Form,
    decimal? AlphaAcidPercent,
    DateTimeOffset? OccurredAt,
    Guid? EventStepId = null
);
