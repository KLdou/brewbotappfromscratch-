namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Single-bot runtime boundary for authenticated bounded Telegram webhook ingress and single-flight
/// bounded dispatch passes.
/// </summary>
public interface ITelegramRuntime
{
    /// <summary>
    /// Verifies the webhook secret header, reads a bounded UTF-8 JSON body without disposing
    /// <paramref name="body"/>, and quarantines supported private text updates.
    /// </summary>
    Task<TelegramRuntimeReceiveOutcome> ReceiveAsync(
        string? secretTokenHeader,
        Stream body,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Runs at most one bounded recovery pass over both inbox and reply lanes using ephemeral
    /// per-lane cursors. Concurrent overlapping requests are rejected without doing work.
    /// </summary>
    Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
        CancellationToken cancellationToken = default
    );
}
