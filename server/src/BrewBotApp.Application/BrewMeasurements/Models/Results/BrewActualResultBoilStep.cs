namespace BrewBotApp.Application.BrewMeasurements.Models.Results;

public sealed record BrewActualResultBoilStep(
    Guid UserId,
    Guid BrewSessionId,
    Guid StepId,
    long ConcurrencyVersion,
    string Kind,
    string Status,
    DateTimeOffset? ActualStartAt,
    DateTimeOffset? ActualEndAt
);
