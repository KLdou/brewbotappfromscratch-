using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Application.Common.Identity;

public sealed class QueryAccessService : IQueryAccessService
{
    private readonly IApplicationActorContext actorContext;

    public QueryAccessService(IApplicationActorContext actorContext)
    {
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public (Guid UserId, QueryError? Error) CheckAccess(
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = this.actorContext.UserId;
        return userId == Guid.Empty
            ? (Guid.Empty, new QueryError(QueryFailureKind.AuthenticationRequired))
            : (userId, null);
    }
}
