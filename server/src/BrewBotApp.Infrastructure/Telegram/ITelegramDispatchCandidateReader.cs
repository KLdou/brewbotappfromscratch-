namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Scoped read-only discovery port for bounded Telegram slash inbox and reply outbox candidates.
/// </summary>
internal interface ITelegramDispatchCandidateReader
{
    Task<IReadOnlyList<TelegramDispatchCandidate>> ReadInboxCandidatesAsync(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyList<TelegramDispatchCandidate>> ReadReplyCandidatesAsync(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        CancellationToken cancellationToken = default
    );
}
