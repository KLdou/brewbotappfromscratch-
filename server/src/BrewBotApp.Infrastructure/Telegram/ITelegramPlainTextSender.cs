namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Adapter port for sending a single private plain-text Telegram reply with no parse mode and
/// link previews disabled. Implementations must not include raw sensitive transport errors or
/// credentials in returned results.
/// </summary>
internal interface ITelegramPlainTextSender
{
    /// <summary>
    /// Performs at most one plain-text send attempt for <paramref name="request"/>.
    /// Return <see cref="TelegramPlainTextSendStatus.Sent"/> only with a positive Telegram message id,
    /// <see cref="TelegramPlainTextSendStatus.RetryableNotSent"/> only when definitely not accepted by Telegram,
    /// and <see cref="TelegramPlainTextSendStatus.Ambiguous"/> whenever acceptance is uncertain.
    /// </summary>
    Task<TelegramPlainTextSendResult> SendPlainTextAsync(
        TelegramPlainTextSendRequest request,
        CancellationToken cancellationToken = default
    );
}
