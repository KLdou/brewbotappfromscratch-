namespace BrewBotApp.Application.Notifications;

public sealed record AcknowledgeReminderCommand(
    string IdempotencyKey,
    Guid NotificationId,
    long ExpectedNotificationConcurrencyVersion
);

public sealed record PreparedAcknowledgeReminder(
    AcknowledgeReminderCommand Command,
    string RequestHash
);

public sealed record ReminderAcknowledgementResult(
    Guid NotificationId,
    string Status,
    DateTimeOffset AcknowledgedAtUtc,
    long NotificationConcurrencyVersion,
    bool WasReplayed,
    Guid OperationId,
    DateTimeOffset CommittedAt
);
