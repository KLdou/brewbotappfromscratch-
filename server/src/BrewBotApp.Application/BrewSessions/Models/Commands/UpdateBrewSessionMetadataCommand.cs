namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record UpdateBrewSessionMetadataCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedConcurrencyVersion,
    BrewSessionFieldPatch<string?> Name = default,
    BrewSessionFieldPatch<string?> InternalNotes = default,
    BrewSessionFieldPatch<string?> PublicNotes = default
);
