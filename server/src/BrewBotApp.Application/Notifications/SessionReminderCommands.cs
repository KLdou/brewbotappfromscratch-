using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Notifications;

public sealed class SessionReminderCommands(
    ICommandAccessService commandAccessService,
    ISessionReminderWriteRepository repository
) : ISessionReminderCommands
{
    private readonly ICommandAccessService commandAccessService =
        commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
    private readonly ISessionReminderWriteRepository repository =
        repository ?? throw new ArgumentNullException(nameof(repository));

    public Task<CommandResult<SessionReminderSettingsResult>> SetSessionRemindersAsync(
        SetSessionRemindersCommand command,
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
                CommandResult<SessionReminderSettingsResult>.Failure(accessError)
            );
        }

        if (
            !SessionReminderValidation.TryValidateSetSessionReminders(
                command,
                out var normalized,
                out var remindersEnabled,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<SessionReminderSettingsResult>.Failure(validationError!)
            );
        }

        var requestHash = SessionReminderHash.ComputeSetSessionRemindersHash(
            normalized!,
            remindersEnabled
        );
        return this.repository.SetSessionRemindersAsync(
            ownerId,
            new PreparedSetSessionReminders(normalized!, remindersEnabled, requestHash),
            cancellationToken
        );
    }

    public Task<CommandResult<SessionReminderSettingsResult>> ChangeReminderStepAsync(
        ChangeSessionReminderStepCommand command,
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
                CommandResult<SessionReminderSettingsResult>.Failure(accessError)
            );
        }

        if (
            !SessionReminderValidation.TryValidateChangeReminderStep(
                command,
                out var normalized,
                out var validationError
            )
        )
        {
            return Task.FromResult(
                CommandResult<SessionReminderSettingsResult>.Failure(validationError!)
            );
        }

        var requestHash = SessionReminderHash.ComputeChangeReminderStepHash(normalized!);
        return this.repository.ChangeReminderStepAsync(
            ownerId,
            new PreparedChangeSessionReminderStep(normalized!, requestHash),
            cancellationToken
        );
    }
}
