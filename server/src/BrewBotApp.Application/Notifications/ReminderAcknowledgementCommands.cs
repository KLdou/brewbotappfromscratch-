using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Notifications;

public sealed class ReminderAcknowledgementCommands(
    ICommandAccessService commandAccessService,
    IReminderAcknowledgementWriteRepository repository
) : IReminderAcknowledgementCommands
{
    private readonly ICommandAccessService commandAccessService =
        commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
    private readonly IReminderAcknowledgementWriteRepository repository =
        repository ?? throw new ArgumentNullException(nameof(repository));

    public Task<CommandResult<ReminderAcknowledgementResult>> AcknowledgeReminderAsync(
        AcknowledgeReminderCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (ownerId, accessError) = this.commandAccessService.CheckMutationAccess(
            cancellationToken
        );
        if (accessError is not null)
        {
            return Task.FromResult(
                CommandResult<ReminderAcknowledgementResult>.Failure(accessError)
            );
        }

        if (
            !ReminderAcknowledgementValidation.TryValidateAcknowledgeReminder(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<ReminderAcknowledgementResult>.Failure(validationError!)
            );
        }

        var requestHash = ReminderAcknowledgementHash.ComputeAcknowledgeReminderHash(normalized!);
        return this.repository.AcknowledgeReminderAsync(
            ownerId,
            new PreparedAcknowledgeReminder(normalized!, requestHash),
            cancellationToken
        );
    }
}
