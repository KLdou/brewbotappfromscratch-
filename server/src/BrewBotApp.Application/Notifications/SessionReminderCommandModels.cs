namespace BrewBotApp.Application.Notifications;

public enum SessionReminderStepRole
{
    MashIn = 1,
    MashOut = 2,
    GravityCheck = 3,
}

public enum SessionReminderStepAction
{
    Set = 1,
    Clear = 2,
}

public sealed record SetSessionRemindersCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    bool? RemindersEnabled
);

public sealed record ChangeSessionReminderStepCommand(
    string IdempotencyKey,
    Guid BrewSessionId,
    long ExpectedSessionConcurrencyVersion,
    SessionReminderStepRole Role,
    SessionReminderStepAction Action,
    Guid StepId,
    long ExpectedStepConcurrencyVersion
);

public sealed record PreparedSetSessionReminders(
    SetSessionRemindersCommand Command,
    bool RemindersEnabled,
    string RequestHash
);

public sealed record PreparedChangeSessionReminderStep(
    ChangeSessionReminderStepCommand Command,
    string RequestHash
);

public sealed record SessionReminderSettingsResult(
    Guid BrewSessionId,
    long SessionConcurrencyVersion,
    bool RemindersEnabled,
    Guid? BoilStepId,
    Guid? MashInStepId,
    Guid? MashOutStepId,
    Guid? GravityCheckStepId,
    bool WasReplayed,
    Guid OperationId,
    DateTimeOffset CommittedAt
);
