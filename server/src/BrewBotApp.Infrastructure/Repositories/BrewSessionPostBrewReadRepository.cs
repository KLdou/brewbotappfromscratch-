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

        var rows = await BuildEquipmentUsesSnapshotQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                this.unitOfWork.GetTable<BrewEquipmentUseRow>(),
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                query.BrewSessionId,
                query.IncludeArchivedSession
            )
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return QueryResult<BrewSessionEquipmentUsesResult>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        var header = rows[0];
        var allUses = new List<BrewSessionEquipmentUseSummary>(rows.Count);
        foreach (var row in rows)
        {
            if (!row.UseId.HasValue)
            {
                continue;
            }

            allUses.Add(
                new BrewSessionEquipmentUseSummary(
                    row.UseId.Value,
                    row.EquipmentId!.Value,
                    row.PlanEquipmentId,
                    row.Role!,
                    row.NameSnapshot!,
                    row.EquipmentKind,
                    row.EquipmentOperationalStatus,
                    row.CapacityMl,
                    row.Watts,
                    row.StartedAt!.Value,
                    row.EndedAt,
                    row.EndEventId,
                    row.ConcurrencyVersion!.Value
                )
            );
        }

        var totalCount = allUses.Count;
        var activeCount = allUses.Count(u => u.EndedAt is null);
        IReadOnlyList<BrewSessionEquipmentUseSummary> filtered = query.ActiveOnly
            ? allUses.Where(u => u.EndedAt is null).ToArray()
            : allUses;

        return QueryResult<BrewSessionEquipmentUsesResult>.Success(
            new BrewSessionEquipmentUsesResult(
                header.SessionId,
                header.SessionStatus,
                header.SessionConcurrencyVersion,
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

        var rows = await BuildPackagingSnapshotQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                this.unitOfWork.GetTable<PackagingEntryRow>(),
                ownerId,
                query.BrewSessionId,
                query.IncludeArchivedSession
            )
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return QueryResult<BrewSessionPackagingSummary>.Failure(
                new QueryError(QueryFailureKind.NotFound, "BrewSessionId")
            );
        }

        var header = rows[0];
        var entries = new List<BrewSessionPackagingEntrySummary>(rows.Count);
        var totalVolume = 0m;
        long totalContainers = 0;
        foreach (var row in rows)
        {
            if (!row.EntryId.HasValue)
            {
                continue;
            }

            var entry = new BrewSessionPackagingEntrySummary(
                row.EntryId.Value,
                row.ContainerKind!,
                row.FilledCount!.Value,
                row.NominalVolumeMl!.Value,
                row.LineTotalVolumeMl!.Value,
                row.PackagedOn!.Value,
                row.OperationId!.Value,
                row.CreatedAt!.Value
            );
            entries.Add(entry);
            totalVolume += entry.LineTotalVolumeMl;
            totalContainers += entry.FilledCount;
        }

        return QueryResult<BrewSessionPackagingSummary>.Success(
            new BrewSessionPackagingSummary(
                header.SessionId,
                header.SessionStatus,
                header.SessionConcurrencyVersion,
                entries,
                totalVolume,
                totalContainers
            )
        );
    }

    internal static IQueryable<EquipmentUseSnapshotRow> BuildEquipmentUsesSnapshotQueryable(
        IQueryable<BrewSessionRow> sessions,
        IQueryable<BrewEquipmentUseRow> uses,
        IQueryable<EquipmentRow> equipment,
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchivedSession
    )
    {
        var usesWithEquipment =
            from u in uses.AsNoTracking()
            join eq in equipment.AsNoTracking()
                on new { u.UserId, u.EquipmentId } equals new { eq.UserId, EquipmentId = eq.Id }
                into eqGroup
            from eq in eqGroup.DefaultIfEmpty()
            where u.UserId == ownerId && u.BrewSessionId == brewSessionId
            select new
            {
                u.UserId,
                u.BrewSessionId,
                u.Id,
                u.EquipmentId,
                u.PlanEquipmentId,
                u.Role,
                u.NameSnapshot,
                EquipmentKind = eq != null ? eq.Kind : null,
                EquipmentOperationalStatus = eq != null ? eq.OperationalStatus : null,
                u.CapacityMl,
                u.Watts,
                u.StartedAt,
                u.EndedAt,
                u.EndEventId,
                u.ConcurrencyVersion,
            };

        return from s in sessions.AsNoTracking()
            where
                s.UserId == ownerId
                && s.Id == brewSessionId
                && (includeArchivedSession || s.ArchivedAt == null)
            join ue in usesWithEquipment
                on new { s.UserId, BrewSessionId = s.Id } equals new { ue.UserId, ue.BrewSessionId }
                into useGroup
            from ue in useGroup.DefaultIfEmpty()
            orderby ue != null ? (DateTimeOffset?)ue.StartedAt : null, ue != null
                ? (Guid?)ue.Id
                : null
            select new EquipmentUseSnapshotRow
            {
                SessionId = s.Id,
                SessionStatus = s.Status,
                SessionConcurrencyVersion = s.ConcurrencyVersion,
                UseId = ue != null ? (Guid?)ue.Id : null,
                EquipmentId = ue != null ? (Guid?)ue.EquipmentId : null,
                PlanEquipmentId = ue != null ? ue.PlanEquipmentId : null,
                Role = ue != null ? ue.Role : null,
                NameSnapshot = ue != null ? ue.NameSnapshot : null,
                EquipmentKind = ue != null ? ue.EquipmentKind : null,
                EquipmentOperationalStatus = ue != null ? ue.EquipmentOperationalStatus : null,
                CapacityMl = ue != null ? ue.CapacityMl : null,
                Watts = ue != null ? ue.Watts : null,
                StartedAt = ue != null ? (DateTimeOffset?)ue.StartedAt : null,
                EndedAt = ue != null ? ue.EndedAt : null,
                EndEventId = ue != null ? ue.EndEventId : null,
                ConcurrencyVersion = ue != null ? (long?)ue.ConcurrencyVersion : null,
            };
    }

    internal static IQueryable<PackagingSnapshotRow> BuildPackagingSnapshotQueryable(
        IQueryable<BrewSessionRow> sessions,
        IQueryable<PackagingEntryRow> entries,
        Guid ownerId,
        Guid brewSessionId,
        bool includeArchivedSession
    ) =>
        from s in sessions.AsNoTracking()
        where
            s.UserId == ownerId
            && s.Id == brewSessionId
            && (includeArchivedSession || s.ArchivedAt == null)
        join p in entries
            .AsNoTracking()
            .Where(p => p.UserId == ownerId && p.BrewSessionId == brewSessionId)
            on new { s.UserId, BrewSessionId = s.Id } equals new { p.UserId, p.BrewSessionId }
            into entryGroup
        from p in entryGroup.DefaultIfEmpty()
        orderby p != null ? (DateOnly?)p.PackagedOn : null, p != null
            ? (DateTimeOffset?)p.CreatedAt
            : null, p != null ? (Guid?)p.Id : null
        select new PackagingSnapshotRow
        {
            SessionId = s.Id,
            SessionStatus = s.Status,
            SessionConcurrencyVersion = s.ConcurrencyVersion,
            EntryId = p != null ? (Guid?)p.Id : null,
            ContainerKind = p != null ? p.ContainerKind : null,
            FilledCount = p != null ? (int?)p.FilledCount : null,
            NominalVolumeMl = p != null ? (decimal?)p.NominalVolumeMl : null,
            LineTotalVolumeMl = p != null ? (decimal?)(p.FilledCount * p.NominalVolumeMl) : null,
            PackagedOn = p != null ? (DateOnly?)p.PackagedOn : null,
            OperationId = p != null ? (Guid?)p.OperationId : null,
            CreatedAt = p != null ? (DateTimeOffset?)p.CreatedAt : null,
        };

    internal sealed class EquipmentUseSnapshotRow
    {
        public Guid SessionId { get; init; }
        public string SessionStatus { get; init; } = string.Empty;
        public long SessionConcurrencyVersion { get; init; }
        public Guid? UseId { get; init; }
        public Guid? EquipmentId { get; init; }
        public Guid? PlanEquipmentId { get; init; }
        public string? Role { get; init; }
        public string? NameSnapshot { get; init; }
        public string? EquipmentKind { get; init; }
        public string? EquipmentOperationalStatus { get; init; }
        public decimal? CapacityMl { get; init; }
        public int? Watts { get; init; }
        public DateTimeOffset? StartedAt { get; init; }
        public DateTimeOffset? EndedAt { get; init; }
        public Guid? EndEventId { get; init; }
        public long? ConcurrencyVersion { get; init; }
    }

    internal sealed class PackagingSnapshotRow
    {
        public Guid SessionId { get; init; }
        public string SessionStatus { get; init; } = string.Empty;
        public long SessionConcurrencyVersion { get; init; }
        public Guid? EntryId { get; init; }
        public string? ContainerKind { get; init; }
        public int? FilledCount { get; init; }
        public decimal? NominalVolumeMl { get; init; }
        public decimal? LineTotalVolumeMl { get; init; }
        public DateOnly? PackagedOn { get; init; }
        public Guid? OperationId { get; init; }
        public DateTimeOffset? CreatedAt { get; init; }
    }
}
