using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;

namespace BrewBotApp.Application.BrewSessions.Commands;

public sealed class BrewSessionLifecycleCommands : IBrewSessionLifecycleCommands
{
    private readonly ICommandAccessService commandAccessService;
    private readonly IBrewSessionWriteRepository writeRepository;

    public BrewSessionLifecycleCommands(
        ICommandAccessService commandAccessService,
        IBrewSessionWriteRepository writeRepository
    )
    {
        this.commandAccessService =
            commandAccessService ?? throw new ArgumentNullException(nameof(commandAccessService));
        this.writeRepository =
            writeRepository ?? throw new ArgumentNullException(nameof(writeRepository));
    }

    public Task<CommandResult<StartBrewSessionResult>> StartSessionAsync(
        StartBrewSessionCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(CommandResult<StartBrewSessionResult>.Failure(authError!));
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<StartBrewSessionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<StartBrewSessionResult>.Failure(error!));
        }

        if (command.BrewPlanId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<StartBrewSessionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewPlanId")
                )
            );
        }

        if (command.ExpectedPlanConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<StartBrewSessionResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedPlanConcurrencyVersion"
                    )
                )
            );
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalName(
                command.Name,
                "Name",
                out var normalizedName,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<StartBrewSessionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.InternalNotes,
                "InternalNotes",
                out var normalizedInternalNotes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<StartBrewSessionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalNotes(
                command.PublicNotes,
                "PublicNotes",
                out var normalizedPublicNotes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<StartBrewSessionResult>.Failure(error!));
        }

        if (
            !BrewSessionValidation.TryNormalizeOptionalTimestamp(
                command.StartedAt,
                "StartedAt",
                out var normalizedStartedAt,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<StartBrewSessionResult>.Failure(error!));
        }

        var requestHash = BrewSessionStartRequestHash.Compute(
            command.BrewPlanId,
            command.ExpectedPlanConcurrencyVersion,
            command.ConfirmStartWithShortfalls,
            normalizedName,
            normalizedStartedAt,
            normalizedInternalNotes,
            normalizedPublicNotes
        );

        var prepared = new PreparedStartBrewSession(
            idempotencyKey,
            requestHash,
            command.BrewPlanId,
            command.ExpectedPlanConcurrencyVersion,
            command.ConfirmStartWithShortfalls,
            normalizedName,
            normalizedStartedAt,
            normalizedInternalNotes,
            normalizedPublicNotes
        );

        return this.writeRepository.StartSessionAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<UpdateBrewSessionMetadataResult>> UpdateSessionMetadataAsync(
        UpdateBrewSessionMetadataCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!this.TryGetAuthenticatedOwner(out var ownerId, out var authError))
        {
            return Task.FromResult(
                CommandResult<UpdateBrewSessionMetadataResult>.Failure(authError!)
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewSessionMetadataResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        if (
            !BrewSessionValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var idempotencyKey,
                out var error
            )
        )
        {
            return Task.FromResult(CommandResult<UpdateBrewSessionMetadataResult>.Failure(error!));
        }

        if (command.BrewSessionId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewSessionMetadataResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "BrewSessionId")
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                CommandResult<UpdateBrewSessionMetadataResult>.Failure(
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "ExpectedConcurrencyVersion"
                    )
                )
            );
        }

        if (
            !command.Name.IsSpecified
            && !command.InternalNotes.IsSpecified
            && !command.PublicNotes.IsSpecified
        )
        {
            return Task.FromResult(
                CommandResult<UpdateBrewSessionMetadataResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidRequest, "command")
                )
            );
        }

        var normalizedName = BrewSessionFieldPatch<string?>.Unspecified;
        if (command.Name.IsSpecified)
        {
            if (
                !BrewSessionValidation.TryNormalizeOptionalName(
                    command.Name.Value,
                    "Name",
                    out var validName,
                    out error
                )
            )
            {
                return Task.FromResult(
                    CommandResult<UpdateBrewSessionMetadataResult>.Failure(error!)
                );
            }

            normalizedName = BrewSessionFieldPatch<string?>.Of(validName);
        }

        var normalizedInternal = BrewSessionFieldPatch<string?>.Unspecified;
        if (command.InternalNotes.IsSpecified)
        {
            if (
                !BrewSessionValidation.TryNormalizeOptionalNotes(
                    command.InternalNotes.Value,
                    "InternalNotes",
                    out var validInternal,
                    out error
                )
            )
            {
                return Task.FromResult(
                    CommandResult<UpdateBrewSessionMetadataResult>.Failure(error!)
                );
            }

            normalizedInternal = BrewSessionFieldPatch<string?>.Of(validInternal);
        }

        var normalizedPublic = BrewSessionFieldPatch<string?>.Unspecified;
        if (command.PublicNotes.IsSpecified)
        {
            if (
                !BrewSessionValidation.TryNormalizeOptionalNotes(
                    command.PublicNotes.Value,
                    "PublicNotes",
                    out var validPublic,
                    out error
                )
            )
            {
                return Task.FromResult(
                    CommandResult<UpdateBrewSessionMetadataResult>.Failure(error!)
                );
            }

            normalizedPublic = BrewSessionFieldPatch<string?>.Of(validPublic);
        }

        var requestHash = BrewSessionMetadataRequestHash.Compute(
            command.BrewSessionId,
            command.ExpectedConcurrencyVersion,
            normalizedName,
            normalizedInternal,
            normalizedPublic
        );

        var prepared = new PreparedUpdateBrewSessionMetadata(
            idempotencyKey,
            requestHash,
            command.BrewSessionId,
            command.ExpectedConcurrencyVersion,
            normalizedName,
            normalizedInternal,
            normalizedPublic
        );

        return this.writeRepository.UpdateSessionMetadataAsync(
            ownerId,
            prepared,
            cancellationToken
        );
    }

    private bool TryGetAuthenticatedOwner(out Guid ownerId, out CommandError? error)
    {
        (ownerId, error) = this.commandAccessService.CheckMutationAccess();
        return error is null;
    }
}
