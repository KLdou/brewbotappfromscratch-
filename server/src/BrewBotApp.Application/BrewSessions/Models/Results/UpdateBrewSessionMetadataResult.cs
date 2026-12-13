namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record UpdateBrewSessionMetadataResult(
    Guid OperationId,
    BrewSessionDetails SessionDetails,
    long SessionConcurrencyVersion,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
