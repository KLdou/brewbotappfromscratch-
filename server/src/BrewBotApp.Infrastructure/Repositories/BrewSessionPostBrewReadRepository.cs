using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewSessionPostBrewReadRepository : IBrewSessionPostBrewReadRepository
{
    private readonly IUnitOfWork unitOfWork;

    public BrewSessionPostBrewReadRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<QueryResult<BrewSessionEquipmentUsesResult>> ListEquipmentUsesAsync(
        Guid ownerId,
        BrewSessionEquipmentUsesQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var session = await BuildSessionHeaderQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                query.BrewSessionId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null || (!query.IncludeArchivedSession && session.ArchivedAt.HasValue))
        {
            return QueryResult<BrewSessionEquipmentUsesResult>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        var allUses = await BuildEquipmentUsesQueryable(
                this.unitOfWork.GetTable<BrewEquipmentUseRow>(),
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                query.BrewSessionId
            )
            .ToListAsync(cancellationToken);

        var totalCount = allUses.Count;
        var activeCount = allUses.Count(u => u.EndedAt is null);
        IReadOnlyList<BrewSessionEquipmentUseSummary> filtered = query.ActiveOnly
            ? allUses.Where(u => u.EndedAt is null).ToArray()
            : allUses;

        return QueryResult<BrewSessionEquipmentUsesResult>.Success(
            new BrewSessionEquipmentUsesResult(
                session.Id,
                session.Status,
                session.ConcurrencyVersion,
                filtered,
                activeCount,
                totalCount
            )
        );
    }

    public async Task<QueryResult<BrewSessionPackagingSummary>> ListPackagingEntriesAsync(
        Guid ownerId,
        BrewSessionPackagingQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(query);

        var session = await BuildSessionHeaderQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                query.BrewSessionId
            )
            .SingleOrDefaultAsync(cancellationToken);

        if (session is null || (!query.IncludeArchivedSession && session.ArchivedAt.HasValue))
        {
            return QueryResult<BrewSessionPackagingSummary>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        var entries = await BuildPackagingEntriesQueryable(
                this.unitOfWork.GetTable<PackagingEntryRow>(),
                ownerId,
                query.BrewSessionId
            )
            .ToListAsync(cancellationToken);

        var totalVolume = 0m;
        var totalContainers = 0;
        foreach (var entry in entries)
        {
            totalVolume += entry.LineTotalVolumeMl;
            totalContainers += entry.FilledCount;
        }

        return QueryResult<BrewSessionPackagingSummary>.Success(
            new BrewSessionPackagingSummary(
                session.Id,
                session.Status,
                session.ConcurrencyVersion,
                entries,
                totalVolume,
                totalContainers
            )
        );
    }

    internal static IQueryable<SessionHeaderProjection> BuildSessionHeaderQueryable(
        IQueryable<BrewSessionRow> sessions,
        Guid ownerId,
        Guid brewSessionId
    ) =>
        sessions
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == brewSessionId)
            .Select(s => new SessionHeaderProjection
            {
                Id = s.Id,
                Status = s.Status,
                ConcurrencyVersion = s.ConcurrencyVersion,
                ArchivedAt = s.ArchivedAt,
            });

    internal static IQueryable<BrewSessionEquipmentUseSummary> BuildEquipmentUsesQueryable(
        IQueryable<BrewEquipmentUseRow> uses,
        IQueryable<EquipmentRow> equipment,
        Guid ownerId,
        Guid brewSessionId
    ) =>
        from u in uses.AsNoTracking()
        join eq in equipment.AsNoTracking()
            on new { u.UserId, u.EquipmentId } equals new { eq.UserId, EquipmentId = eq.Id }
            into eqGroup
        from eq in eqGroup.DefaultIfEmpty()
        where u.UserId == ownerId && u.BrewSessionId == brewSessionId
        orderby u.StartedAt, u.Id
        select new BrewSessionEquipmentUseSummary(
            u.Id,
            u.EquipmentId,
            u.PlanEquipmentId,
            u.Role,
            u.NameSnapshot,
            eq != null ? eq.Kind : null,
            eq != null ? eq.OperationalStatus : null,
            u.CapacityMl,
            u.Watts,
            u.StartedAt,
            u.EndedAt,
            u.EndEventId,
            u.ConcurrencyVersion
        );

    internal static IQueryable<BrewSessionPackagingEntrySummary> BuildPackagingEntriesQueryable(
        IQueryable<PackagingEntryRow> entries,
        Guid ownerId,
        Guid brewSessionId
    ) =>
        entries
            .AsNoTracking()
            .Where(p => p.UserId == ownerId && p.BrewSessionId == brewSessionId)
            .OrderBy(p => p.PackagedOn)
            .ThenBy(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .Select(p => new BrewSessionPackagingEntrySummary(
                p.Id,
                p.ContainerKind,
                p.FilledCount,
                p.NominalVolumeMl,
                p.FilledCount * p.NominalVolumeMl,
                p.PackagedOn,
                p.OperationId,
                p.CreatedAt
            ));

    internal sealed class SessionHeaderProjection
    {
        public Guid Id { get; init; }
        public string Status { get; init; } = string.Empty;
        public long ConcurrencyVersion { get; init; }
        public DateTimeOffset? ArchivedAt { get; init; }
    }
}
