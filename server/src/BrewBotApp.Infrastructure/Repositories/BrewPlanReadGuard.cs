using BrewBotApp.Application.Common.Queries;

namespace BrewBotApp.Infrastructure.Repositories;

// Pure validation seam; no entity materialization is required by the query projection.
public static class BrewPlanReadGuard
{
    public static QueryError? ValidateRoot(
        Guid ownerId,
        Guid planId,
        Guid currentRevisionId,
        Guid? frozenRevisionId,
        DateTimeOffset? frozenAt,
        Guid? actualRevisionId,
        Guid? actualRevisionOwnerId,
        Guid? actualRevisionPlanId,
        int? actualRevisionNumber
    )
    {
        if (
            ownerId == Guid.Empty
            || planId == Guid.Empty
            || currentRevisionId == Guid.Empty
            || actualRevisionId is null
            || actualRevisionOwnerId != ownerId
            || actualRevisionPlanId != planId
            || actualRevisionId != currentRevisionId
            || actualRevisionNumber is null
            || actualRevisionNumber < 1
        )
        {
            return new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId");
        }

        if (
            (frozenRevisionId is null) != (frozenAt is null)
            || (frozenRevisionId is not null && frozenRevisionId != currentRevisionId)
        )
        {
            return new QueryError(QueryFailureKind.InvalidData, "FrozenRevisionId");
        }

        return null;
    }
}
