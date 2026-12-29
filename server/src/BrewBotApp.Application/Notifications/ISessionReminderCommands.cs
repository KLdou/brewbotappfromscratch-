using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Notifications;

public interface ISessionReminderCommands
{
    Task<CommandResult<SessionReminderSettingsResult>> SetSessionRemindersAsync(
        SetSessionRemindersCommand command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SessionReminderSettingsResult>> ChangeReminderStepAsync(
        ChangeSessionReminderStepCommand command,
        CancellationToken cancellationToken = default
    );
}

public interface ISessionReminderWriteRepository
{
    Task<CommandResult<SessionReminderSettingsResult>> SetSessionRemindersAsync(
        Guid ownerId,
        PreparedSetSessionReminders command,
        CancellationToken cancellationToken = default
    );

    Task<CommandResult<SessionReminderSettingsResult>> ChangeReminderStepAsync(
        Guid ownerId,
        PreparedChangeSessionReminderStep command,
        CancellationToken cancellationToken = default
    );
}
