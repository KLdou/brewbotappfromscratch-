using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Notifications;

public interface ISessionReminderReadQueries
{
    Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
        SessionRemindersQuery query,
        CancellationToken cancellationToken = default
    );
}
