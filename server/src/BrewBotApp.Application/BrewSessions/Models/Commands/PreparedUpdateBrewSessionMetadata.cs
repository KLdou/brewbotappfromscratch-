namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record PreparedUpdateBrewSessionMetadata(
    string IdempotencyKey,
    string RequestHash,
    Guid BrewSessionId,
    long ExpectedConcurrencyVersion,
    BrewSessionFieldPatch<string?> Name,
    BrewSessionFieldPatch<string?> InternalNotes,
    BrewSessionFieldPatch<string?> PublicNotes
);
