using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Notifications;

public interface ISessionReminderReadRepository
{
    Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
        Guid ownerId,
        SessionRemindersQuery query,
        CancellationToken cancellationToken = default
    );
}
