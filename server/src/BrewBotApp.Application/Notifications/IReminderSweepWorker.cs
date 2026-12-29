namespace BrewBotApp.Application.Notifications;

public interface IReminderSweepWorker
{
    Task<ReminderSweepTickResult> RunTickAsync(
        Guid workerId,
        TimeSpan leaseDuration,
        IReminderSendTransport transport,
        int pageSize,
        ReminderSweepCursor? continuation = null,
        CancellationToken cancellationToken = default
    );
}
