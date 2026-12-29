namespace BrewBotApp.Application.Notifications;

public interface IReminderSweepDiscoveryRepository
{
    Task<ReminderSweepDiscoveryPage> DiscoverAsync(
        int pageSize,
        ReminderSweepCursor? continuation = null,
        CancellationToken cancellationToken = default
    );
}
