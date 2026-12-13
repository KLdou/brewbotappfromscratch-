using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Common.Identity;

public interface ICommandAccessService
{
    (Guid UserId, CommandError? Error) CheckMutationAccess(
        CancellationToken cancellationToken = default
    );
}
