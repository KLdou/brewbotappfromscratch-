using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewSessions.Commands;

public sealed class BrewSessionStepCommands : IBrewSessionStepCommands
{
    private readonly ICommandAccessService commandAccessService;
    private readonly IBrewSessionWriteRepository writeRepository;

    public BrewSessionStepCommands(
        ICommandAccessService commandAccessService,
        IBrewSessionWriteRepository writeRepository
    )
    {
        this.commandAccessService =
            commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
    }

    public Task<CommandResult<BrewSessionStepTransitionResult>> StartStepAsync(
        StartBrewSessionStepCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !TryValidateStepIdentifiers(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.StepId,
                command.ExpectedSessionConcurrencyVersion,
                command.ExpectedStepConcurrencyVersion,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var normalizedNotes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.OccurredAt,
                "OccurredAt",
                out var normalizedOccurredAt,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        var requestHash = BrewSessionStepStartRequestHash.Compute(
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedOccurredAt,
            normalizedNotes
        );

        var prepared = new PreparedStartBrewSessionStep(
            idempotencyKey,
            requestHash,
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedOccurredAt,
            normalizedNotes
        );

        return this.writeRepository.StartStepAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<BrewSessionStepTransitionResult>> CompleteStepAsync(
        CompleteBrewSessionStepCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !TryValidateStepIdentifiers(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.StepId,
                command.ExpectedSessionConcurrencyVersion,
                command.ExpectedStepConcurrencyVersion,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var normalizedNotes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.OccurredAt,
                "OccurredAt",
                out var normalizedOccurredAt,
                out error
            )
            || !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.ActualStartAt,
                "ActualStartAt",
                out var normalizedActualStartAt,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            normalizedOccurredAt.HasValue
            && normalizedActualStartAt.HasValue
            && normalizedOccurredAt.Value < normalizedActualStartAt.Value
        )
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "OccurredAt")
                )
            );
        }

        var requestHash = BrewSessionStepCompleteRequestHash.Compute(
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedOccurredAt,
            normalizedActualStartAt,
            normalizedNotes
        );

        var prepared = new PreparedCompleteBrewSessionStep(
            idempotencyKey,
            requestHash,
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedOccurredAt,
            normalizedActualStartAt,
            normalizedNotes
        );

        return this.writeRepository.CompleteStepAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<BrewSessionStepTransitionResult>> ReportTemperatureReachedAsync(
        ReportBrewTemperatureReachedCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !TryValidateStepIdentifiers(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.StepId,
                command.ExpectedSessionConcurrencyVersion,
                command.ExpectedStepConcurrencyVersion,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryValidateOptionalTemperatureC(
                command.ReportedTemperatureC,
                "ReportedTemperatureC",
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.Notes,
                "Notes",
                out var normalizedNotes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.ReachedAt,
                "ReachedAt",
                out var normalizedReachedAt,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        var requestHash = BrewSessionTemperatureReachedRequestHash.Compute(
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedReachedAt,
            command.ReportedTemperatureC,
            command.AutoStartNextStep,
            normalizedNotes
        );

        var prepared = new PreparedReportBrewTemperatureReached(
            idempotencyKey,
            requestHash,
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedReachedAt,
            command.ReportedTemperatureC,
            command.AutoStartNextStep,
            normalizedNotes
        );

        return this.writeRepository.ReportTemperatureReachedAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    public Task<CommandResult<BrewSessionStepTransitionResult>> CorrectStepTimingAsync(
        CorrectBrewSessionStepTimingCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !TryValidateStepIdentifiers(
                command.IdempotencyKey,
                command.BrewSessionId,
                command.StepId,
                command.ExpectedSessionConcurrencyVersion,
                command.ExpectedStepConcurrencyVersion,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        if (!command.ActualStartAt.IsSpecified && !command.ActualEndAt.IsSpecified)
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (command.ActualStartAt.IsSpecified)
        {
            if (
                !BrewSessionValidation.TryNormalizeTimestamp(
                    command.ActualStartAt.Value,
                    "ActualStartAt",
                    out _,
                    out error
                )
            )
            {
                return Task.FromResult(
                    CommandResult<BrewSessionStepTransitionResult>.Failure(error!)
                );
            }
        }

        if (command.ActualEndAt.IsSpecified)
        {
            if (
                !BrewSessionValidation.TryNormalizeTimestamp(
                    command.ActualEndAt.Value,
                    "ActualEndAt",
                    out _,
                    out error
                )
            )
            {
                return Task.FromResult(
                    CommandResult<BrewSessionStepTransitionResult>.Failure(error!)
                );
            }
        }

        var normalizedStart = command.ActualStartAt.IsSpecified
            ? BrewSessionFieldPatch<DateTimeOffset>.Of(
                BrewSessionValidation.NormalizeUtcToMicroseconds(command.ActualStartAt.Value)
            )
            : BrewSessionFieldPatch<DateTimeOffset>.Unspecified;

        var normalizedEnd = command.ActualEndAt.IsSpecified
            ? BrewSessionFieldPatch<DateTimeOffset>.Of(
                BrewSessionValidation.NormalizeUtcToMicroseconds(command.ActualEndAt.Value)
            )
            : BrewSessionFieldPatch<DateTimeOffset>.Unspecified;

        if (
            normalizedStart.IsSpecified
            && normalizedEnd.IsSpecified
            && normalizedEnd.Value < normalizedStart.Value
        )
        {
            return Task.FromResult(
                CommandResult<BrewSessionStepTransitionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "ActualEndAt")
                )
            );
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalReason(
                command.Reason,
                out var reason,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<BrewSessionStepTransitionResult>.Failure(error!));
        }

        var requestHash = BrewSessionStepTimingCorrectionRequestHash.Compute(
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedStart,
            normalizedEnd,
            reason
        );

        var prepared = new PreparedCorrectBrewSessionStepTiming(
            idempotencyKey,
            requestHash,
            command.BrewSessionId,
            command.StepId,
            command.ExpectedSessionConcurrencyVersion,
            command.ExpectedStepConcurrencyVersion,
            normalizedStart,
            normalizedEnd,
            reason
        );

        return this.writeRepository.CorrectStepTimingAsync(ownerId, prepared, cancellationToken);
    }

    private bool TryGetAuthenticatedOwner(out Guid ownerId, out CommandError? error)
    {
        (ownerId, error) = this.commandAccessService.CheckMutationAccess();
        return error is null;
    }

    private static bool TryValidateStepIdentifiers(
        string? rawIdempotencyKey,
        Guid brewSessionId,
        Guid stepId,
        long expectedSessionConcurrencyVersion,
        long? expectedStepConcurrencyVersion,
        out string idempotencyKey,
        out CommandError? error
    )
    {
        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                rawIdempotencyKey,
                out idempotencyKey,
                out error
            )
        )
        {
            return false;
        }

        if (brewSessionId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "BrewSessionId");
            return false;
        }

        if (stepId == Guid.Empty)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "StepId");
            return false;
        }

        if (expectedSessionConcurrencyVersion < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedSessionConcurrencyVersion"
            );
            return false;
        }

        if (expectedStepConcurrencyVersion.HasValue && expectedStepConcurrencyVersion.Value < 1L)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "ExpectedStepConcurrencyVersion"
            );
            return false;
        }

        error = null;
        return true;
    }
}
