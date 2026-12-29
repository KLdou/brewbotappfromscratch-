namespace BrewBotApp.Application.Notifications;

/// <summary>
/// Outbound payload passed to a reminder transport adapter.
/// Transport implementations MUST deduplicate by <see cref="IdempotencyKey"/> across concurrent
/// submissions and retries, including after an ambiguous send outcome or a worker crash before
/// database commit. Telegram delivery is at-least-once; exact-once delivery is not promised.
/// </summary>
public sealed record ReminderSendTransportRequest(
    long TelegramChatId,
    string Body,
    string IdempotencyKey
);

public enum ReminderSendTransportOutcomeKind
{
    Sent = 1,
    TransientFailure = 2,
    PermanentFailure = 3,
    Ambiguous = 4,
}

public sealed record ReminderSendTransportResult
{
    private ReminderSendTransportResult(
        ReminderSendTransportOutcomeKind kind,
        long? externalMessageId,
        string? errorCode
    )
    {
        this.Kind = kind;
        this.ExternalMessageId = externalMessageId;
        this.ErrorCode = errorCode;
    }

    public ReminderSendTransportOutcomeKind Kind { get; }

    public long? ExternalMessageId { get; }

    public string? ErrorCode { get; }

    public static ReminderSendTransportResult Sent(long? externalMessageId = null)
    {
        if (externalMessageId.HasValue && externalMessageId.Value <= 0L)
        {
            throw new ArgumentOutOfRangeException(
                nameof(externalMessageId),
                "External message ID must be positive when specified."
            );
        }

        return new ReminderSendTransportResult(
            ReminderSendTransportOutcomeKind.Sent,
            externalMessageId,
            null
        );
    }

    public static ReminderSendTransportResult TransientFailure(string errorCode) =>
        new(
            ReminderSendTransportOutcomeKind.TransientFailure,
            null,
            ReminderSendPolicy.NormalizeErrorCode(
                errorCode,
                ReminderSendPolicy.TransientFallbackErrorCode
            )
        );

    public static ReminderSendTransportResult PermanentFailure(string errorCode) =>
        new(
            ReminderSendTransportOutcomeKind.PermanentFailure,
            null,
            ReminderSendPolicy.NormalizeErrorCode(
                errorCode,
                ReminderSendPolicy.PermanentFallbackErrorCode
            )
        );

    public static ReminderSendTransportResult Ambiguous(string? errorCode = null) =>
        new(
            ReminderSendTransportOutcomeKind.Ambiguous,
            null,
            ReminderSendPolicy.NormalizeErrorCode(
                errorCode,
                ReminderSendPolicy.AmbiguousFallbackErrorCode
            )
        );
}

/// <summary>
/// External delivery transport port passed explicitly to <see cref="IReminderSendService"/>.
/// DI resolution of reminder send services must not require a registered transport.
/// Implementations must deduplicate by <see cref="ReminderSendTransportRequest.IdempotencyKey"/>
/// across concurrent calls, retries, ambiguous outcomes, and crashes before DB commit.
/// </summary>
public interface IReminderSendTransport
{
    Task<ReminderSendTransportResult> SendAsync(
        ReminderSendTransportRequest request,
        CancellationToken cancellationToken = default
    );
}
