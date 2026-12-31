namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Scoped read-only discovery port for bounded Telegram ordinary private text inbox candidates.
/// </summary>
internal interface ITelegramOrdinaryTextCandidateReader
{
    Task<IReadOnlyList<TelegramDispatchCandidate>> ReadOrdinaryInboxCandidatesAsync(
        string botKey,
        DateTimeOffset nowUtc,
        int limit,
        TelegramDispatchCursor? after,
        CancellationToken cancellationToken = default
    );
}
