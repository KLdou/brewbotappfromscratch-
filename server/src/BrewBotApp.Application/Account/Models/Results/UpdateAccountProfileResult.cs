namespace BrewBotApp.Application.Account.Models.Results;

public sealed record UpdateAccountProfileResult(
    Guid OperationId,
    Guid UserId,
    string? DisplayName,
    long ProfileConcurrencyVersion,
    DateTimeOffset UpdatedAt,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
