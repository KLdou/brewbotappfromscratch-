namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Scoped transactional persistence port for one fenced Telegram reply outbox delivery attempt.
/// Each operation must execute in its own short database transaction and must never hold a
/// transaction across any external sender call.
/// </summary>
internal interface ITelegramReplyDeliveryStore
{
    /// <summary>
    /// Atomically claims the outbox row identified by <paramref name="botKey"/> and original user
    /// <paramref name="messageId"/> for <paramref name="leaseDuration"/> when pending or expired.
    /// Returns only the newly issued live fence, or <see langword="null"/> when unavailable.
    /// </summary>
    Task<TelegramReplyDeliveryLeaseFence?> TryClaimAsync(
        string botKey,
        Guid messageId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// In a short transaction, revalidates the actual live lease matching <paramref name="botKey"/>
    /// and exact <paramref name="fence"/> (message id, version, token, UTC microsecond deadline),
    /// the original verified private inbox, conversation, active identity, and allowlist.
    /// Returns <see cref="TelegramReplyDeliveryReadStatus.AccessLost"/> only on explicit permanent
    /// access loss, <see cref="TelegramReplyDeliveryReadStatus.Ready"/> with a verified snapshot
    /// when safe to send, or <see cref="TelegramReplyDeliveryReadStatus.Unavailable"/> when stale or unavailable.
    /// </summary>
    Task<TelegramReplyDeliveryReadResult> ReadForSendAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Conditionally transitions the outbox row to <see cref="TelegramReplyDeliveryStatus.Suppressed"/>
    /// in a short transaction only if the same <paramref name="botKey"/> and exact live
    /// <paramref name="fence"/> still match.
    /// </summary>
    Task<bool> TrySuppressAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Conditionally transitions the outbox row to <see cref="TelegramReplyDeliveryStatus.Sent"/>
    /// with positive <paramref name="telegramMessageId"/> in a short transaction only if the same
    /// <paramref name="botKey"/> and exact live <paramref name="fence"/> still match.
    /// </summary>
    Task<bool> TryMarkSentAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        long telegramMessageId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Conditionally releases the outbox row back to <see cref="TelegramReplyDeliveryStatus.Pending"/>
    /// in a short transaction only if the same <paramref name="botKey"/> and exact live
    /// <paramref name="fence"/> still match.
    /// </summary>
    Task<bool> TryReleaseForRetryAsync(
        string botKey,
        TelegramReplyDeliveryLeaseFence fence,
        CancellationToken cancellationToken = default
    );
}
