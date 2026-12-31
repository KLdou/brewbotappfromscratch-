namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Single-bot opt-in runtime boundary for independent single-flight recovery of stored ordinary
/// private Telegram text updates.
/// </summary>
public interface ITelegramOrdinaryTextRuntime
{
    /// <summary>
    /// Attempts at most one bounded recovery step over the ordinary private text inbox lane
    /// using an ephemeral seek cursor. Concurrent overlapping calls return
    /// <see cref="TelegramRuntimeDispatchOutcome.Busy"/> without doing work.
    /// </summary>
    Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
        CancellationToken cancellationToken = default
    );
}
