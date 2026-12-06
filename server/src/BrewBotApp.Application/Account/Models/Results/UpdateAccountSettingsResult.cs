namespace BrewBotApp.Application.Account.Models.Results;

public sealed record UpdateAccountSettingsResult(
    Guid OperationId,
    AccountSettingsDetails Settings,
    bool WasCreated,
    DateTimeOffset CommittedAt,
    bool WasReplayed
);
