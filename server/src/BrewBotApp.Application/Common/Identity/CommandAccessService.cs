using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Common.Identity;

public sealed class CommandAccessService : ICommandAccessService
{
    private readonly IApplicationActorContext actorContext;

    public CommandAccessService(IApplicationActorContext actorContext)
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public (Guid UserId, CommandError? Error) CheckMutationAccess(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = this.actorContext.UserId;
        if (userId == Guid.Empty)
        {
            return (Guid.Empty, new CommandError(CommandFailureKind.AuthenticationRequired));
        }

        if (!this.actorContext.CanMutateDomain)
        {
            return (Guid.Empty, new CommandError(CommandFailureKind.PermissionDenied));
        }

        return (userId, null);
    }
}
