namespace BrewBotApp.Application.Notifications;

public interface IReminderSendService
{
    Task<ReminderSendResult> SendAsync(
        ClaimedReminderDelivery claim,
        IReminderSendTransport transport,
        CancellationToken cancellationToken = default
    );
}
