using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Notifications;

public interface IReminderAcknowledgementCommands
{
    Task<CommandResult<ReminderAcknowledgementResult>> AcknowledgeReminderAsync(
        AcknowledgeReminderCommand command,
        CancellationToken cancellationToken = default
    );
}

public interface IReminderAcknowledgementWriteRepository
{
    Task<CommandResult<ReminderAcknowledgementResult>> AcknowledgeReminderAsync(
        Guid ownerId,
        PreparedAcknowledgeReminder command,
        CancellationToken cancellationToken = default
    );
}
