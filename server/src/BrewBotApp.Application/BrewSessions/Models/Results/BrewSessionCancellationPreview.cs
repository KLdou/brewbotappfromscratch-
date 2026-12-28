namespace BrewBotApp.Application.BrewSessions.Models.Results;

public sealed record BrewSessionCancellationPreview(
    string PreviewHash,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc
);
