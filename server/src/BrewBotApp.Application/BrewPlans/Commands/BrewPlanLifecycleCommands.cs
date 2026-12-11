using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewPlans.Commands;

public sealed class BrewPlanLifecycleCommands : IBrewPlanLifecycleCommands
{
    private readonly IApplicationActorContext actorContext;
    private readonly IBrewPlanLifecycleWriteRepository writeRepository;

    public BrewPlanLifecycleCommands(
        IApplicationActorContext actorContext,
        IBrewPlanLifecycleWriteRepository writeRepository
    )
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
    }

    public Task<CommandResult<ScheduleBrewPlanResult>> SchedulePlanAsync(
        ScheduleBrewPlanCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<ScheduleBrewPlanResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<ScheduleBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<ScheduleBrewPlanResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<ScheduleBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<ScheduleBrewPlanResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        if (
            !BrewPlanValidation.TryNormalizeSchedule(
                command.SchedulePrecision,
                command.ScheduledOn,
                command.ScheduledAt,
                command.ScheduleTimeZone,
                out var precision,
                out var scheduledOn,
                out var scheduledAt,
                out var timeZone,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<ScheduleBrewPlanResult>.Failure(error!));
        }

        var requestHash = BrewPlanScheduleRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            precision,
            scheduledOn,
            scheduledAt,
            timeZone
        );

        var prepared = new PreparedScheduleBrewPlan(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            precision,
            scheduledOn,
            scheduledAt,
            timeZone
        );

        return this.writeRepository.SchedulePlanAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<ConfirmBrewPlanResult>> ConfirmPlanAsync(
        ConfirmBrewPlanCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<ConfirmBrewPlanResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<ConfirmBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<ConfirmBrewPlanResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<ConfirmBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<ConfirmBrewPlanResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        var requestHash = BrewPlanConfirmRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion
        );

        var prepared = new PreparedConfirmBrewPlan(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion
        );

        return this.writeRepository.ConfirmPlanAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<CancelBrewPlanResult>> CancelPlanAsync(
        CancelBrewPlanCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<CancelBrewPlanResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<CancelBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<CancelBrewPlanResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<CancelBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<CancelBrewPlanResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        if (
            !BrewPlanValidation.TryNormalizeOptionalReason(
                command.Reason,
                out var reason,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<CancelBrewPlanResult>.Failure(error!));
        }

        var requestHash = BrewPlanCancelRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            reason
        );

        var prepared = new PreparedCancelBrewPlan(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            reason
        );

        return this.writeRepository.CancelPlanAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<RetryBrewPlanResult>> RetryPlanAsync(
        RetryBrewPlanCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<RetryBrewPlanResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<RetryBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<RetryBrewPlanResult>.Failure(error!));
        }

        if (command.SourceBrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<RetryBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "SourceBrewPlanId")
                )
            );
        }

        string? normalizedName = null;
        if (command.Name is not null)
        {
            if (
                !BrewPlanValidation.TryNormalizeName(
                    command.Name,
                    "Name",
                    out var validName,
                    out error
                )
            )
            {
                return Task.FromResult(CommandResult<RetryBrewPlanResult>.Failure(error!));
            }

            normalizedName = validName;
        }

        if (
            !BrewPlanValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var notes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<RetryBrewPlanResult>.Failure(error!));
        }

        var requestHash = BrewPlanRetryRequestHash.Compute(
            command.SourceBrewPlanId,
            normalizedName,
            notes,
            command.AllowArchivedSource
        );

        var prepared = new PreparedRetryBrewPlan(
            idempotencyKey,
            requestHash,
            command.SourceBrewPlanId,
            normalizedName,
            notes,
            command.AllowArchivedSource
        );

        return this.writeRepository.RetryPlanAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<ArchiveBrewPlanResult>> ArchivePlanAsync(
        ArchiveBrewPlanCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<ArchiveBrewPlanResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<ArchiveBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewPlanValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<ArchiveBrewPlanResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<ArchiveBrewPlanResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<ArchiveBrewPlanResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        var requestHash = BrewPlanArchiveRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion
        );

        var prepared = new PreparedArchiveBrewPlan(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion
        );

        return this.writeRepository.ArchivePlanAsync(ownerId, prepared, cancellationToken);
    }

    private bool TryGetAuthenticatedOwner(out Guid ownerId, out CommandError? error)
    {
        ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.AuthenticationRequired);
            return false;
        }

        error = null;
        return true;
    }
}
