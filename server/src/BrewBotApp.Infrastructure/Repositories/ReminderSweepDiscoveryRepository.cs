using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class ReminderSweepDiscoveryRepository : IReminderSweepDiscoveryRepository
{
    public const int MinPageSize = 1;
    public const int MaxPageSize = 200;

    private const string planStatusPlanned = "Planned";
    private const string sessionStatusBrewing = "Brewing";
    private const string sessionStatusFermenting = "Fermenting";
    private const string sessionStatusPackaging = "Packaging";
    private const string notificationKindCustom = "Custom";

    private readonly IUnitOfWork unitOfWork;

    public ReminderSweepDiscoveryRepository(IUnitOfWork unitOfWork)
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    internal static void ValidateArguments(int pageSize, ReminderSweepCursor? continuation)
    {
        if (pageSize < MinPageSize || pageSize > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                pageSize,
                $"Page size must be between {MinPageSize} and {MaxPageSize}."
            );
        }

        if (continuation is null)
        {
            return;
        }

        if (continuation.Phase is not (ReminderSweepPhase.Plans or ReminderSweepPhase.Sessions))
        {
            throw new ArgumentOutOfRangeException(
                nameof(continuation),
                continuation.Phase,
                "Unsupported reminder sweep phase."
            );
        }

        if (continuation.LastId == Guid.Empty)
        {
            throw new ArgumentException(
                "Continuation LastId must not be empty.",
                nameof(continuation)
            );
        }
    }

    internal static IQueryable<ReminderReconciliationScope> BuildPlanRootsQueryable(
        IQueryable<BrewPlanRow> plans,
        IQueryable<NotificationRow> notifications,
        Guid? afterPlanId,
        int take
    )
    {
        var query = plans
            .AsNoTracking()
            .Where(p =>
                (p.ArchivedAt == null && p.Status == planStatusPlanned)
                || notifications.Any(n =>
                    n.UserId == p.UserId
                    && n.BrewPlanId == p.Id
                    && n.BrewSessionId == null
                    && n.Kind != notificationKindCustom
                    && (
                        n.Status == ReminderNotificationStatuses.Pending
                        || n.Status == ReminderNotificationStatuses.Sent
                        || n.Status == ReminderNotificationStatuses.Failed
                    )
                )
            );

        if (afterPlanId.HasValue)
        {
            var cursorId = afterPlanId.Value;
            query = query.Where(p => p.Id.CompareTo(cursorId) > 0);
        }

        return query
            .OrderBy(p => p.Id)
            .Select(p => new ReminderReconciliationScope(p.UserId, p.Id, null))
            .Take(take);
    }

    internal static IQueryable<ReminderReconciliationScope> BuildSessionRootsQueryable(
        IQueryable<BrewSessionRow> sessions,
        IQueryable<NotificationRow> notifications,
        Guid? afterSessionId,
        int take
    )
    {
        var query = sessions
            .AsNoTracking()
            .Where(s =>
                (
                    s.ArchivedAt == null
                    && s.RemindersEnabled
                    && (
                        s.Status == sessionStatusBrewing
                        || s.Status == sessionStatusFermenting
                        || s.Status == sessionStatusPackaging
                    )
                )
                || notifications.Any(n =>
                    n.UserId == s.UserId
                    && n.BrewPlanId == s.BrewPlanId
                    && n.BrewSessionId == s.Id
                    && n.Kind != notificationKindCustom
                    && (
                        n.Status == ReminderNotificationStatuses.Pending
                        || n.Status == ReminderNotificationStatuses.Sent
                        || n.Status == ReminderNotificationStatuses.Failed
                    )
                )
            );

        if (afterSessionId.HasValue)
        {
            var cursorId = afterSessionId.Value;
            query = query.Where(s => s.Id.CompareTo(cursorId) > 0);
        }

        return query
            .OrderBy(s => s.Id)
            .Select(s => new ReminderReconciliationScope(s.UserId, s.BrewPlanId, s.Id))
            .Take(take);
    }

    public async Task<ReminderSweepDiscoveryPage> DiscoverAsync(
        int pageSize,
        ReminderSweepCursor? continuation = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateArguments(pageSize, continuation);

        var scopes = new List<ReminderReconciliationScope>(pageSize);
        var notifications = this.unitOfWork.GetTable<NotificationRow>();

        if (continuation is null || continuation.Phase == ReminderSweepPhase.Plans)
        {
            var planBatch = await BuildPlanRootsQueryable(
                    this.unitOfWork.GetTable<BrewPlanRow>(),
                    notifications,
                    continuation?.LastId,
                    pageSize + 1
                )
                .ToListAsync(cancellationToken);

            if (planBatch.Count > pageSize)
            {
                for (var i = 0; i < pageSize; i++)
                {
                    scopes.Add(planBatch[i]);
                }

                return new ReminderSweepDiscoveryPage(
                    scopes,
                    new ReminderSweepCursor(ReminderSweepPhase.Plans, scopes[^1].BrewPlanId)
                );
            }

            scopes.AddRange(planBatch);
            if (scopes.Count == pageSize)
            {
                return new ReminderSweepDiscoveryPage(
                    scopes,
                    new ReminderSweepCursor(ReminderSweepPhase.Plans, scopes[^1].BrewPlanId)
                );
            }
        }

        var remaining = pageSize - scopes.Count;
        var afterSessionId = continuation is { Phase: ReminderSweepPhase.Sessions }
            ? continuation.LastId
            : (Guid?)null;

        var sessionBatch = await BuildSessionRootsQueryable(
                this.unitOfWork.GetTable<BrewSessionRow>(),
                notifications,
                afterSessionId,
                remaining + 1
            )
            .ToListAsync(cancellationToken);

        if (sessionBatch.Count > remaining)
        {
            for (var i = 0; i < remaining; i++)
            {
                scopes.Add(sessionBatch[i]);
            }

            return new ReminderSweepDiscoveryPage(
                scopes,
                new ReminderSweepCursor(
                    ReminderSweepPhase.Sessions,
                    scopes[^1].BrewSessionId!.Value
                )
            );
        }

        scopes.AddRange(sessionBatch);
        return new ReminderSweepDiscoveryPage(scopes, null);
    }
}
