namespace BrewBotApp.Application.Account.Models.Commands;

public sealed record UpdateAccountProfileCommand(
    string IdempotencyKey,
    long ExpectedConcurrencyVersion,
    AccountFieldPatch<string> DisplayName = default
);
