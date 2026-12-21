namespace BrewBotApp.Infrastructure.Repositories;

public sealed record BrewActualResultWriteContext(
    Guid OwnerId,
    Guid BrewSessionId,
    long SessionConcurrencyVersion,
    DateTimeOffset OperationAtUtc,
    IReadOnlyDictionary<Guid, Guid>? OperationCreatedCorrectionIdsByRevisionId = null
);
