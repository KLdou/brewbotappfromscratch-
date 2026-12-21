namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionBoilStepResult(
    Guid BrewSessionId,
    long SessionConcurrencyVersion,
    string Action,
    Guid StepId,
    BrewSessionBoilStepSnapshot? PreviousSelection,
    BrewSessionBoilStepSnapshot? CurrentSelection,
    bool Committed,
    bool WasReplayed,
    Guid? OperationId,
    DateTimeOffset? CommittedAt,
    BrewSessionBoilStepPreview? Preview
);
