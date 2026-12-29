namespace BrewBotApp.Application.Notifications;

public enum ReminderSendStatus
{
    Sent = 1,
    RetryScheduled = 2,
    Failed = 3,
    Ambiguous = 4,
    Suppressed = 5,
    StaleClaim = 6,
    Conflict = 7,
    InvalidData = 8,
    NotFound = 9,
}

public sealed record ReminderSendResult
{
    private ReminderSendResult(
        ReminderSendStatus status,
        Guid deliveryId,
        long? concurrencyVersion,
        DateTimeOffset? sentAtUtc,
        DateTimeOffset? notBeforeUtc,
        long? externalMessageId,
        string? errorCode,
        string? field,
        bool transportAttempted
    )
    {
        this.Status = status;
        this.DeliveryId = deliveryId;
        this.ConcurrencyVersion = concurrencyVersion;
        this.SentAtUtc = sentAtUtc;
        this.NotBeforeUtc = notBeforeUtc;
        this.ExternalMessageId = externalMessageId;
        this.ErrorCode = errorCode;
        this.Field = field;
        this.TransportAttempted = transportAttempted;
    }

    public ReminderSendStatus Status { get; }

    public Guid DeliveryId { get; }

    public long? ConcurrencyVersion { get; }

    public DateTimeOffset? SentAtUtc { get; }

    public DateTimeOffset? NotBeforeUtc { get; }

    public long? ExternalMessageId { get; }

    public string? ErrorCode { get; }

    public string? Field { get; }

    public bool TransportAttempted { get; }

    public static ReminderSendResult Sent(
        Guid deliveryId,
        long concurrencyVersion,
        DateTimeOffset sentAtUtc,
        long? externalMessageId
    ) =>
        new(
            ReminderSendStatus.Sent,
            deliveryId,
            concurrencyVersion,
            sentAtUtc,
            null,
            externalMessageId,
            null,
            null,
            true
        );

    public static ReminderSendResult RetryScheduled(
        Guid deliveryId,
        long concurrencyVersion,
        DateTimeOffset notBeforeUtc,
        string errorCode
    ) =>
        new(
            ReminderSendStatus.RetryScheduled,
            deliveryId,
            concurrencyVersion,
            null,
            notBeforeUtc,
            null,
            errorCode,
            null,
            true
        );

    public static ReminderSendResult Failed(
        Guid deliveryId,
        long concurrencyVersion,
        string errorCode
    ) =>
        new(
            ReminderSendStatus.Failed,
            deliveryId,
            concurrencyVersion,
            null,
            null,
            null,
            errorCode,
            null,
            true
        );

    public static ReminderSendResult Ambiguous(
        Guid deliveryId,
        long concurrencyVersion,
        string errorCode
    ) =>
        new(
            ReminderSendStatus.Ambiguous,
            deliveryId,
            concurrencyVersion,
            null,
            null,
            null,
            errorCode,
            null,
            true
        );

    public static ReminderSendResult Suppressed(
        Guid deliveryId,
        string field,
        long? concurrencyVersion = null
    ) =>
        new(
            ReminderSendStatus.Suppressed,
            deliveryId,
            concurrencyVersion,
            null,
            null,
            null,
            ReminderSendPolicy.SuppressedErrorCode,
            field,
            false
        );

    public static ReminderSendResult StaleClaim(
        Guid deliveryId,
        string field,
        bool transportAttempted = false
    ) =>
        new(
            ReminderSendStatus.StaleClaim,
            deliveryId,
            null,
            null,
            null,
            null,
            null,
            field,
            transportAttempted
        );

    public static ReminderSendResult Conflict(
        Guid deliveryId,
        string field,
        bool transportAttempted = false
    ) =>
        new(
            ReminderSendStatus.Conflict,
            deliveryId,
            null,
            null,
            null,
            null,
            null,
            field,
            transportAttempted
        );

    public static ReminderSendResult InvalidData(
        Guid deliveryId,
        string field,
        bool transportAttempted = false
    ) =>
        new(
            ReminderSendStatus.InvalidData,
            deliveryId,
            null,
            null,
            null,
            null,
            null,
            field,
            transportAttempted
        );

    public static ReminderSendResult NotFound(Guid deliveryId, string field) =>
        new(ReminderSendStatus.NotFound, deliveryId, null, null, null, null, null, field, false);
}
