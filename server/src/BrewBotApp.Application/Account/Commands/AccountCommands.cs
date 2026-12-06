using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.Account.Commands;

/// <summary>
/// Application command service for updating the authenticated actor's account profile and settings.
/// </summary>
public sealed class AccountCommands : IAccountCommands
{
    private readonly IAccountWriteRepository writeRepository;
    private readonly IApplicationActorContext actorContext;

    public AccountCommands(
        IAccountWriteRepository writeRepository,
        IApplicationActorContext actorContext
    )
    {
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public async Task<CommandResult<UpdateAccountProfileResult>> UpdateProfileAsync(
        UpdateAccountProfileCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !AccountCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(keyError!);
        }

        if (!command.DisplayName.IsSpecified)
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !AccountCommandValidation.TryNormalizeDisplayNamePatch(
                command.DisplayName,
                out var displayNamePatch,
                out var displayNameError
            )
        )
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(displayNameError!);
        }

        if (command.ExpectedConcurrencyVersion <= 0)
        {
            return CommandResult<UpdateAccountProfileResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        var requestHash = AccountProfileUpdateRequestHash.Compute(
            command.ExpectedConcurrencyVersion,
            displayNamePatch
        );

        var prepared = new PreparedAccountProfileUpdate(
            normalizedKey,
            requestHash,
            command.ExpectedConcurrencyVersion,
            displayNamePatch
        );

        return await this.writeRepository.UpdateProfileAsync(ownerId, prepared, cancellationToken);
    }

    public async Task<CommandResult<UpdateAccountSettingsResult>> UpdateSettingsAsync(
        UpdateAccountSettingsCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(
                new CommandError(CommandFailureKind.AuthenticationRequired)
            );
        }

        if (command is null)
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !AccountCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var normalizedKey,
                out var keyError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(keyError!);
        }

        if (
            !command.TimeZone.IsSpecified
            && !command.Language.IsSpecified
            && !command.UnitSystem.IsSpecified
            && !command.DensityUnit.IsSpecified
            && !command.DensityMethod.IsSpecified
            && !command.DefaultDensityDeviceId.IsSpecified
            && !command.RemindersEnabled.IsSpecified
            && !command.RepeatSeconds.IsSpecified
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "command")
            );
        }

        if (
            !AccountCommandValidation.TryNormalizeTimeZonePatch(
                command.TimeZone,
                out var timeZonePatch,
                out var timeZoneError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(timeZoneError!);
        }

        if (
            !AccountCommandValidation.TryNormalizeLanguagePatch(
                command.Language,
                out var languagePatch,
                out var languageError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(languageError!);
        }

        if (
            !AccountCommandValidation.TryNormalizeUnitSystemPatch(
                command.UnitSystem,
                out var unitSystemPatch,
                out var unitSystemError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(unitSystemError!);
        }

        if (
            !AccountCommandValidation.TryNormalizeDensityUnitPatch(
                command.DensityUnit,
                out var densityUnitPatch,
                out var densityUnitError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(densityUnitError!);
        }

        if (
            !AccountCommandValidation.TryNormalizeDensityMethodPatch(
                command.DensityMethod,
                out var densityMethodPatch,
                out var densityMethodError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(densityMethodError!);
        }

        if (
            !AccountCommandValidation.TryNormalizeDeviceIdPatch(
                command.DefaultDensityDeviceId,
                out var defaultDensityDeviceIdPatch,
                out var deviceError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(deviceError!);
        }

        if (
            !AccountCommandValidation.TryNormalizeRemindersEnabledPatch(
                command.RemindersEnabled,
                out var remindersEnabledPatch,
                out var remindersError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(remindersError!);
        }

        if (
            !AccountCommandValidation.TryNormalizeRepeatSecondsPatch(
                command.RepeatSeconds,
                out var repeatSecondsPatch,
                out var repeatSecondsError
            )
        )
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(repeatSecondsError!);
        }

        if (!command.ExpectedConcurrencyVersion.HasValue)
        {
            if (!timeZonePatch.IsSpecified)
            {
                return CommandResult<UpdateAccountSettingsResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "TimeZone")
                );
            }
        }
        else if (command.ExpectedConcurrencyVersion.Value <= 0)
        {
            return CommandResult<UpdateAccountSettingsResult>.Failure(
                new CommandError(CommandFailureKind.InvalidRequest, "ExpectedConcurrencyVersion")
            );
        }

        var requestHash = AccountSettingsUpdateRequestHash.Compute(
            command.ExpectedConcurrencyVersion,
            timeZonePatch,
            languagePatch,
            unitSystemPatch,
            densityUnitPatch,
            densityMethodPatch,
            defaultDensityDeviceIdPatch,
            remindersEnabledPatch,
            repeatSecondsPatch
        );

        var prepared = new PreparedAccountSettingsUpdate(
            normalizedKey,
            requestHash,
            command.ExpectedConcurrencyVersion,
            timeZonePatch,
            languagePatch,
            unitSystemPatch,
            densityUnitPatch,
            densityMethodPatch,
            defaultDensityDeviceIdPatch,
            remindersEnabledPatch,
            repeatSecondsPatch
        );

        return await this.writeRepository.UpdateSettingsAsync(ownerId, prepared, cancellationToken);
    }
}
