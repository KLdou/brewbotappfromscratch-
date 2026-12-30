namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Read-only candidate projection for one dispatch lane containing only internal queue/work
/// identifiers and creation timestamp — never routing details or message payloads.
/// </summary>
internal sealed record TelegramDispatchCandidate(
    Guid QueueId,
    Guid WorkId,
    DateTimeOffset CreatedAtUtc
);

/// <summary>
/// Ephemeral per-bot scheduling cursor for stable seek pagination across dispatch passes.
/// Never used for authorization or as a durable offset.
/// </summary>
internal sealed record TelegramDispatchCursor(DateTimeOffset CreatedAtUtc, Guid QueueId);

/// <summary>
/// Inputs for one explicit bounded recovery pass over a single bot's stored slash inbox and
/// reply outbox lanes.
/// </summary>
internal sealed record TelegramDispatchPassRequest(
    string BotKey,
    int InboxBatchSize,
    int ReplyBatchSize,
    TimeSpan InboxLeaseDuration,
    TimeSpan ReplyLeaseDuration,
    TelegramDispatchCursor? InboxAfter = null,
    TelegramDispatchCursor? ReplyAfter = null
);

/// <summary>
/// Sanitized bounded counts for the slash inbox lane of a single dispatch pass.
/// </summary>
internal sealed record TelegramDispatchInboxCounts(
    int Discovered,
    int Staged,
    int Unavailable,
    int Failed,
    int SkippedDuplicates,
    bool DiscoveryFailed
);

/// <summary>
/// Sanitized bounded counts for the reply outbox lane of a single dispatch pass.
/// </summary>
internal sealed record TelegramDispatchReplyCounts(
    int Discovered,
    int Sent,
    int Suppressed,
    int ReleasedForRetry,
    int Ambiguous,
    int Unavailable,
    int Failed,
    int SkippedDuplicates,
    bool DiscoveryFailed
);

/// <summary>
/// Sanitized summary and next ephemeral cursors from a single bounded dispatch pass.
/// </summary>
internal sealed record TelegramDispatchPassResult(
    TelegramDispatchInboxCounts Inbox,
    TelegramDispatchReplyCounts Reply,
    TelegramDispatchCursor? NextInboxCursor,
    TelegramDispatchCursor? NextReplyCursor
);
