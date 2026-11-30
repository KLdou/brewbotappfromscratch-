using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewSessionRepository : IBrewSessionRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BrewSessionRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewSessionPage>> ListSessionsAsync(
        Guid ownerId,
        BrewSessionListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner ID cannot be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var sessions = this
            .unitOfWork.GetTable<BrewSessionRow>()
            .AsNoTracking()
            .Where(row => row.UserId == ownerId);

        if (query.BrewPlanId is not null)
        {
            var brewPlanId = query.BrewPlanId.Value;
            sessions = sessions.Where(row => row.BrewPlanId == brewPlanId);
        }

        if (!query.IncludeArchived)
        {
            sessions = sessions.Where(row => row.ArchivedAt == null);
        }

        if (query.Statuses is { Count: > 0 })
        {
            sessions = sessions.Where(row => query.Statuses.Contains(row.Status));
        }

        var totalRows = await sessions.CountAsync(cancellationToken);

        List<BrewSessionSummary> items;
        if (totalRows == 0 || query.Offset >= totalRows)
        {
            items = [];
        }
        else
        {
            items = await sessions
                .OrderByDescending(row => row.StartedAt)
                .ThenBy(row => row.Id)
                .Skip(query.Offset)
                .Take(query.Limit)
                .Select(row => new BrewSessionSummary(
                    row.Id,
                    row.BrewPlanId,
                    row.PlanRevisionId,
                    row.Name,
                    row.Status,
                    row.StartedAt,
                    row.CompletedAt,
                    row.CancelledAt,
                    row.CreatedAt,
                    row.UpdatedAt,
                    row.ArchivedAt
                ))
                .ToListAsync(cancellationToken);
        }

        var hasMore = (long)query.Offset + items.Count < totalRows;
        return QueryResult<BrewSessionPage>.Success(
            new BrewSessionPage(query, items, totalRows, hasMore)
        );
    }
}
