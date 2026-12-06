namespace BrewBotApp.Application.Account.Models.Results;

public sealed record AccountProfileDetails(
    Guid UserId,
    string? DisplayName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long ProfileConcurrencyVersion,
    AccountSettingsDetails? Settings
);
