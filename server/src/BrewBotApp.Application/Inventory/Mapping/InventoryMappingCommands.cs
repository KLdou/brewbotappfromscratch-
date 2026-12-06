using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Mapping;

public sealed class InventoryMappingCommands : IInventoryMappingCommands
{
    private readonly IInventoryMappingRepository repository;
    private readonly IApplicationActorContext actorContext;

    public InventoryMappingCommands(
        IInventoryMappingRepository repository,
        IApplicationActorContext actorContext
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public Task<CommandResult<MapInventoryPackageCanonicalResult>> MapPackageToCanonicalAsync(
        MapInventoryPackageCanonicalCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<MapInventoryPackageCanonicalResult>.Failure(
                    new CommandError(CommandFailureKind.AuthenticationRequired)
                )
            );
        }

        if (command is null)
        {
            return Task.FromResult(Failure(CommandFailureKind.InvalidRequest, nameof(command)));
        }

        if (
            !InventoryCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var trimmedIdempotencyKey
            )
        )
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(MapInventoryPackageCanonicalCommand.IdempotencyKey)
                )
            );
        }

        if (command.PackageId == Guid.Empty)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(MapInventoryPackageCanonicalCommand.PackageId)
                )
            );
        }

        if (command.CanonicalIngredientId == Guid.Empty)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(MapInventoryPackageCanonicalCommand.CanonicalIngredientId)
                )
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                Failure(
                    CommandFailureKind.InvalidRequest,
                    nameof(MapInventoryPackageCanonicalCommand.ExpectedConcurrencyVersion)
                )
            );
        }

        var requestHash = InventoryPackageMappingRequestHash.Compute(
            command.PackageId,
            command.CanonicalIngredientId,
            command.ExpectedConcurrencyVersion
        );

        var prepared = new PreparedInventoryPackageMapping(
            trimmedIdempotencyKey,
            requestHash,
            command.PackageId,
            command.CanonicalIngredientId,
            command.ExpectedConcurrencyVersion
        );

        return this.repository.MapPackageToCanonicalAsync(ownerId, prepared, cancellationToken);
    }

    private static CommandResult<MapInventoryPackageCanonicalResult> Failure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<MapInventoryPackageCanonicalResult>.Failure(new CommandError(kind, field));
}
