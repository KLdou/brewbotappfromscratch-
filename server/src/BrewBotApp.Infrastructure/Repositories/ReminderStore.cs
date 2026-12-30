using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

internal static partial class ReminderStore
{
    private const string deliveryStatusSent = "Sent";

    internal sealed record SettingsProjection(bool RemindersEnabled, int RepeatSeconds);

    internal sealed record PlanProjection(
        string Status,
        DateTimeOffset? ArchivedAt,
        DateTimeOffset? FrozenAt,
        string SchedulePrecision,
        DateOnly? ScheduledOn,
        DateTimeOffset? ScheduledAt,
        string? ScheduleTimeZone
    );

    internal sealed record SessionProjection(
        string Status,
        DateTimeOffset? ArchivedAt,
        bool RemindersEnabled,
        DateTimeOffset StartedAt,
        Guid PlanRevisionId,
        Guid? MashInStepId,
        Guid? BoilStepId,
        Guid? GravityCheckStepId,
        Guid? MashOutStepId
    );

    internal sealed record SessionStepProjection(
        Guid StepId,
        Guid? PlanStepId,
        Guid? ParentStepId,
        int Position,
        string Status,
        DateTimeOffset? EstimatedStartAt,
        DateTimeOffset? EstimatedEndAt,
        DateTimeOffset? ActualStartAt,
        DateTimeOffset? ActualEndAt
    );

    internal sealed record PlanStepTimingProjection(
        Guid PlanStepId,
        int? DurationSeconds,
        int? RelativeOffsetSeconds
    );

    internal static IQueryable<SettingsProjection> BuildSettingsQueryable(
        IQueryable<UserSettingsRow> settings,
        Guid ownerId
    ) =>
        settings
            .AsNoTracking()
            .Where(s => s.UserId == ownerId)
            .Select(s => new SettingsProjection(s.RemindersEnabled, s.RepeatSeconds));

    internal static IQueryable<PlanProjection> BuildPlanQueryable(
        IQueryable<BrewPlanRow> plans,
        Guid ownerId,
        Guid brewPlanId
    ) =>
        plans
            .AsNoTracking()
            .Where(p => p.UserId == ownerId && p.Id == brewPlanId)
            .Select(p => new PlanProjection(
                p.Status,
                p.ArchivedAt,
                p.FrozenAt,
                p.SchedulePrecision,
                p.ScheduledOn,
                p.ScheduledAt,
                p.ScheduleTimeZone
            ));

    internal static IQueryable<Guid> BuildStartedPlanSessionIdsQueryable(
        IQueryable<BrewSessionRow> sessions,
        Guid ownerId,
        Guid brewPlanId
    ) =>
        sessions
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewPlanId == brewPlanId)
            .Select(s => s.Id);

    internal static IQueryable<SessionProjection> BuildSessionQueryable(
        IQueryable<BrewSessionRow> sessions,
        Guid ownerId,
        Guid brewPlanId,
        Guid brewSessionId
    ) =>
        sessions
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewPlanId == brewPlanId && s.Id == brewSessionId)
            .Select(s => new SessionProjection(
                s.Status,
                s.ArchivedAt,
                s.RemindersEnabled,
                s.StartedAt,
                s.PlanRevisionId,
                s.MashInStepId,
                s.BoilStepId,
                s.GravityCheckStepId,
                s.MashOutStepId
            ));

    internal static IQueryable<SessionStepProjection> BuildSessionStepsQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid brewPlanId,
        Guid brewSessionId
    ) =>
        steps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewPlanId == brewPlanId
                && s.BrewSessionId == brewSessionId
            )
            .Select(s => new SessionStepProjection(
                s.Id,
                s.PlanStepId,
                s.ParentStepId,
                s.Position,
                s.Status,
                s.EstimatedStartAt,
                s.EstimatedEndAt,
                s.ActualStartAt,
                s.ActualEndAt
            ));

    internal static IQueryable<PlanStepTimingProjection> BuildPlanStepTimingsQueryable(
        IQueryable<BrewPlanStepRow> planSteps,
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId
    ) =>
        planSteps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.BrewPlanId == brewPlanId
                && s.PlanRevisionId == planRevisionId
            )
            .Select(s => new PlanStepTimingProjection(
                s.Id,
                s.DurationSeconds,
                s.RelativeOffsetSeconds
            ));

    internal static IQueryable<ExistingReminderNotification> BuildExistingNotificationsQueryable(
        IQueryable<NotificationRow> notifications,
        IQueryable<NotificationDeliveryItemRow> deliveryItems,
        IQueryable<NotificationDeliveryRow> deliveries,
        ReminderReconciliationScope scope
    )
    {
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(deliveryItems);
        ArgumentNullException.ThrowIfNull(deliveries);
        ArgumentNullException.ThrowIfNull(scope);
        ValidateScope(scope);

        var ownerId = scope.UserId;
        var brewPlanId = scope.BrewPlanId;
        var scoped = scope.BrewSessionId.HasValue
            ? notifications
                .AsNoTracking()
                .Where(n =>
                    n.UserId == ownerId
                    && n.BrewPlanId == brewPlanId
                    && n.BrewSessionId == scope.BrewSessionId.Value
                    && n.Kind != ReminderReconciliation.KindCustom
                )
            : notifications
                .AsNoTracking()
                .Where(n =>
                    n.UserId == ownerId
                    && n.BrewPlanId == brewPlanId
                    && n.BrewSessionId == null
                    && n.Kind != ReminderReconciliation.KindCustom
                );

        return scoped
            .OrderBy(n => n.DeduplicationKey)
            .ThenBy(n => n.ScheduleGeneration)
            .ThenBy(n => n.Id)
            .Select(n => new ExistingReminderNotification(
                n.Id,
                n.UserId,
                n.BrewPlanId,
                n.BrewSessionId,
                n.StepId,
                n.Kind,
                n.DeduplicationKey,
                n.PlannedAt,
                n.BasisActualStartAt,
                n.DelaySeconds,
                n.ScheduleGeneration,
                n.RepeatSeconds,
                n.Status,
                n.AcknowledgedAt,
                n.ConcurrencyVersion,
                (
                    from item in deliveryItems
                    join delivery in deliveries
                        on new { item.UserId, Id = item.DeliveryId } equals new
                        {
                            delivery.UserId,
                            delivery.Id,
                        }
                    where
                        item.UserId == ownerId
                        && item.NotificationId == n.Id
                        && delivery.UserId == ownerId
                        && delivery.Status == deliveryStatusSent
                        && delivery.SentAt.HasValue
                    select delivery.SentAt
                ).Max()
            ));
    }

    internal static IQueryable<OccupiedReminderGeneration> BuildOccupiedGenerationsQueryable(
        IQueryable<NotificationRow> notifications,
        Guid ownerId,
        IReadOnlyCollection<string> deduplicationKeys
    )
    {
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(deduplicationKeys);
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("OwnerId must not be empty.", nameof(ownerId));
        }

        var distinctKeys = deduplicationKeys
            .Where(static k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return notifications
            .AsNoTracking()
            .Where(n => n.UserId == ownerId && distinctKeys.Contains(n.DeduplicationKey))
            .OrderBy(n => n.DeduplicationKey)
            .ThenBy(n => n.ScheduleGeneration)
            .Select(n => new OccupiedReminderGeneration(
                n.UserId,
                n.DeduplicationKey,
                n.ScheduleGeneration
            ));
    }

    internal static async Task<ReminderReconciliationInput> LoadReconciliationInputAsync(
        IUnitOfWork unitOfWork,
        ReminderReconciliationScope scope,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(scope);
        ValidateScope(scope);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedNow = InventoryAuditJson.TruncateToUtcMicroseconds(now);

        var settings = await BuildSettingsQueryable(
                unitOfWork.GetTable<UserSettingsRow>(),
                scope.UserId
            )
            .SingleOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            throw new InvalidOperationException("Scoped reminder settings were not found.");
        }

        IReadOnlyList<ReminderSchedule.Candidate> desired;
        if (!scope.BrewSessionId.HasValue)
        {
            var plan = await BuildPlanQueryable(
                    unitOfWork.GetTable<BrewPlanRow>(),
                    scope.UserId,
                    scope.BrewPlanId
                )
                .SingleOrDefaultAsync(cancellationToken);
            if (plan is null)
            {
                throw new InvalidOperationException("Scoped brew plan was not found.");
            }

            var hasStartedSession = await BuildStartedPlanSessionIdsQueryable(
                    unitOfWork.GetTable<BrewSessionRow>(),
                    scope.UserId,
                    scope.BrewPlanId
                )
                .AnyAsync(cancellationToken);

            desired = PlanReminderSchedule.ForPlan(
                new PlanReminderSchedule.PlanInput(
                    scope.UserId,
                    scope.BrewPlanId,
                    plan.Status,
                    IsArchived: plan.ArchivedAt.HasValue,
                    IsFrozen: plan.FrozenAt.HasValue,
                    HasStartedSession: hasStartedSession,
                    GlobalRemindersEnabled: settings.RemindersEnabled,
                    RepeatSeconds: settings.RepeatSeconds,
                    SchedulePrecision: plan.SchedulePrecision,
                    ScheduledOn: plan.ScheduledOn,
                    ScheduledAt: plan.ScheduledAt,
                    ScheduleTimeZone: plan.ScheduleTimeZone
                )
            );
        }
        else
        {
            var sessionId = scope.BrewSessionId.Value;
            var session = await BuildSessionQueryable(
                    unitOfWork.GetTable<BrewSessionRow>(),
                    scope.UserId,
                    scope.BrewPlanId,
                    sessionId
                )
                .SingleOrDefaultAsync(cancellationToken);
            if (session is null)
            {
                throw new InvalidOperationException("Scoped brew session was not found.");
            }

            var stepRows = await BuildSessionStepsQueryable(
                    unitOfWork.GetTable<BrewSessionStepRow>(),
                    scope.UserId,
                    scope.BrewPlanId,
                    sessionId
                )
                .ToListAsync(cancellationToken);

            var planStepTimings = await BuildPlanStepTimingsQueryable(
                    unitOfWork.GetTable<BrewPlanStepRow>(),
                    scope.UserId,
                    scope.BrewPlanId,
                    session.PlanRevisionId
                )
                .ToListAsync(cancellationToken);
            var timingsByPlanStepId = planStepTimings.ToDictionary(t => t.PlanStepId);

            var stepNodes = new List<BrewSessionStepScheduler.StepScheduleNode>(stepRows.Count);
            foreach (var step in stepRows)
            {
                PlanStepTimingProjection? timing = null;
                if (step.PlanStepId.HasValue)
                {
                    timingsByPlanStepId.TryGetValue(step.PlanStepId.Value, out timing);
                }

                stepNodes.Add(
                    new BrewSessionStepScheduler.StepScheduleNode(
                        step.StepId,
                        step.ParentStepId,
                        step.Position,
                        step.Status,
                        timing?.DurationSeconds,
                        timing?.RelativeOffsetSeconds,
                        step.EstimatedStartAt,
                        step.EstimatedEndAt,
                        step.ActualStartAt,
                        step.ActualEndAt
                    )
                );
            }

            desired = ReminderSchedule.ForSession(
                new ReminderSchedule.SessionInput(
                    scope.UserId,
                    scope.BrewPlanId,
                    sessionId,
                    session.Status,
                    IsArchived: session.ArchivedAt.HasValue,
                    GlobalRemindersEnabled: settings.RemindersEnabled,
                    SessionRemindersEnabled: session.RemindersEnabled,
                    RepeatSeconds: settings.RepeatSeconds,
                    StartedAt: session.StartedAt,
                    MashInStepId: session.MashInStepId,
                    Steps: stepNodes,
                    BoilStepId: session.BoilStepId,
                    GravityCheckStepId: session.GravityCheckStepId,
                    MashOutStepId: session.MashOutStepId
                )
            );
        }

        var existing = await BuildExistingNotificationsQueryable(
                unitOfWork.GetTable<NotificationRow>(),
                unitOfWork.GetTable<NotificationDeliveryItemRow>(),
                unitOfWork.GetTable<NotificationDeliveryRow>(),
                scope
            )
            .ToListAsync(cancellationToken);

        IReadOnlyList<OccupiedReminderGeneration> occupiedGenerations;
        if (desired.Count == 0)
        {
            occupiedGenerations = [];
        }
        else
        {
            var desiredKeys = desired
                .Select(static c => c.DeduplicationKey)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            occupiedGenerations = await BuildOccupiedGenerationsQueryable(
                    unitOfWork.GetTable<NotificationRow>(),
                    scope.UserId,
                    desiredKeys
                )
                .ToListAsync(cancellationToken);
        }

        return new ReminderReconciliationInput(
            scope,
            desired,
            existing,
            normalizedNow,
            occupiedGenerations
        );
    }

    internal static async Task<ReminderReconciliationDecision> LoadReconciliationDecisionAsync(
        IUnitOfWork unitOfWork,
        ReminderReconciliationScope scope,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    )
    {
        var input = await LoadReconciliationInputAsync(unitOfWork, scope, now, cancellationToken);
        return ReminderReconciliation.Reconcile(input);
    }

    private static void ValidateScope(ReminderReconciliationScope scope)
    {
        if (scope.UserId == Guid.Empty)
        {
            throw new ArgumentException("Scope UserId must not be empty.", nameof(scope));
        }

        if (scope.BrewPlanId == Guid.Empty)
        {
            throw new ArgumentException("Scope BrewPlanId must not be empty.", nameof(scope));
        }

        if (scope.BrewSessionId == Guid.Empty)
        {
            throw new ArgumentException("Scope BrewSessionId must not be empty.", nameof(scope));
        }
    }
}
