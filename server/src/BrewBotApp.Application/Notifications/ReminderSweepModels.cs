namespace BrewBotApp.Application.Notifications;

public enum ReminderSweepPhase
{
    Plans = 1,
    Sessions = 2,
}

public sealed record ReminderSweepCursor(ReminderSweepPhase Phase, Guid LastId);

public sealed record ReminderSweepDiscoveryPage(
    IReadOnlyList<ReminderReconciliationScope> Scopes,
    ReminderSweepCursor? NextCursor
);

public sealed record ReminderSweepTickResult(
    ReminderSweepCursor? NextCursor,
    int ClaimedCount,
    int SentCount,
    int StaleOrSkippedCount,
    int ErrorCount
);
