namespace BrewBotApp.Application.Notifications;

public enum ReminderReconciliationFailureKind
{
    NotFound = 1,
    Conflict = 2,
    InvalidData = 3,
}

public sealed record ReminderReconciliationError(
    ReminderReconciliationFailureKind Kind,
    string Field
);

public sealed record ResolvedReminderDue(
    Guid NotificationId,
    string DeduplicationKey,
    int ScheduleGeneration,
    string Kind,
    string Status,
    DateTimeOffset DueAtUtc,
    bool IsDue
);

public sealed record ReminderReconciliationApplyOutcome(
    ReminderReconciliationScope Scope,
    DateTimeOffset ReconciledAtUtc,
    int ClosedCount,
    int RepeatUpdatedCount,
    int InsertedCount,
    int InvalidatedDeliveryCount,
    IReadOnlyList<ResolvedReminderDue> EffectiveDueItems
);

public sealed record ReminderReconciliationApplyResult
{
    private ReminderReconciliationApplyResult(
        bool isSuccess,
        ReminderReconciliationApplyOutcome? value,
        ReminderReconciliationError? error
    )
    {
        this.IsSuccess = isSuccess;
        this.Value = value;
        this.Error = error;
    }

    public bool IsSuccess { get; }

    public ReminderReconciliationApplyOutcome? Value { get; }

    public ReminderReconciliationError? Error { get; }

    public static ReminderReconciliationApplyResult Success(
        ReminderReconciliationApplyOutcome value
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ReminderReconciliationApplyResult(true, value, null);
    }

    public static ReminderReconciliationApplyResult Failure(ReminderReconciliationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new ReminderReconciliationApplyResult(false, null, error);
    }
}

public interface IReminderReconciliationRepository
{
    Task<ReminderReconciliationApplyResult> ReconcileScopeAsync(
        ReminderReconciliationScope scope,
        CancellationToken cancellationToken = default
    );
}
