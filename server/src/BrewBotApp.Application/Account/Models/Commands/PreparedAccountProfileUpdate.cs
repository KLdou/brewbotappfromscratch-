namespace BrewBotApp.Application.Account.Models.Commands;

public sealed record PreparedAccountProfileUpdate(
    string IdempotencyKey,
    string RequestHash,
    long ExpectedConcurrencyVersion,
    AccountFieldPatch<string> DisplayName
);
