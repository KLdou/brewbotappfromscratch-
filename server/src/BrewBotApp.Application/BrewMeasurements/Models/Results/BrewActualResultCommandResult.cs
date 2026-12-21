namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultCommandResult(
    Guid BrewSessionId,
    long SessionConcurrencyVersion,
    Guid OperationId,
    DateTimeOffset CommittedAt,
    bool WasReplayed,
    Guid CalculationId,
    Guid? PreviousCalculationId,
    BrewActualResultSnapshot Snapshot,
    IReadOnlyList<Guid> CreatedCorrectionIds
);
