using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Scoped transactional store port for staging a single exact Telegram slash reply or completing a duplicate update.
/// </summary>
internal interface ITelegramSlashReplyStagingStore
{
    /// <summary>
    /// Atomically stages <paramref name="plainText"/> as the single reply for the original source message
    /// and marks the bound inbox row as processed.
    /// </summary>
    /// <remarks>
    /// Implementations MUST lock and reverify the original live bound inbox fence, enabled access,
    /// verified payload, owner/conversation ownership, and original source message association in one short
    /// transaction before persisting one exact reply keyed by the source message and marking the inbox row
    /// <c>Processed</c>. Implementations MUST never replace an already staged reply.
    /// </remarks>
    Task<bool> TryStageAsync(
        string botKey,
        TelegramInboxBindReceipt bindReceipt,
        TelegramConversationAppendReceipt appendReceipt,
        string plainText,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Marks a duplicate update inbox row complete only when the durable original outcome is confirmed.
    /// </summary>
    /// <remarks>
    /// Implementations MUST lock and reverify the same original source message association, enabled access,
    /// live bound inbox fence, and durable original outcome before returning <see langword="true"/>;
    /// otherwise they MUST return <see langword="false"/>. Implementations MUST never mark a duplicate
    /// complete merely because append returned <see cref="TelegramConversationAppendDisposition.DuplicateUpdate"/>,
    /// and MUST never create or replace a reply.
    /// </remarks>
    Task<bool> TryCompleteDuplicateAsync(
        string botKey,
        TelegramInboxBindReceipt bindReceipt,
        TelegramConversationAppendReceipt appendReceipt,
        CancellationToken cancellationToken = default
    );
}
