using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;

namespace BrewBotApp.Application.Notifications;

public sealed class SessionReminderReadQueries : ISessionReminderReadQueries
{
    private readonly IQueryAccessService accessService;
    private readonly IQueryRequestValidator requestValidator;
    private readonly ISessionReminderReadRepository readRepository;

    public SessionReminderReadQueries(
        IQueryAccessService accessService,
        IQueryRequestValidator requestValidator,
        ISessionReminderReadRepository readRepository
    )
    {
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
        this.requestValidator =
            requestValidator ?? throw new ArgumentNullException(nameof(requestValidator));
        this.readRepository =
            readRepository ?? throw new ArgumentNullException(nameof(readRepository));
    }

    public Task<QueryResult<SessionRemindersPage>> GetSessionRemindersAsync(
        SessionRemindersQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return Task.FromResult(QueryResult<SessionRemindersPage>.Failure(access.Error));
        }

        if (query is null)
        {
            return Task.FromResult(
                QueryResult<SessionRemindersPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "query")
                )
            );
        }

        if (query.BrewSessionId == Guid.Empty)
        {
            return Task.FromResult(
                QueryResult<SessionRemindersPage>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId")
                )
            );
        }

        var paginationError = this.requestValidator.ValidatePagination(query.Offset, query.Limit);
        if (paginationError is not null)
        {
            return Task.FromResult(QueryResult<SessionRemindersPage>.Failure(paginationError));
        }

        return this.readRepository.GetSessionRemindersAsync(
            access.UserId,
            query,
            cancellationToken
        );
    }
}
