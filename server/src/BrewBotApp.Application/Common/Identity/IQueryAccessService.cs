using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Common.Identity;

public interface IQueryAccessService
{
    (Guid UserId, QueryError? Error) CheckAccess(CancellationToken cancellationToken = default);
}
