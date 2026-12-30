using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class SessionReminderWriteRepository
{
    internal sealed record ExistingReminderOperationProjection(
        Guid Id,
        string Kind,
        string RequestHash,
        string Status,
        Guid? TargetSessionId,
        DateTimeOffset? CommittedAt
    );

    internal sealed record OwnedReminderStepProjection(
        Guid StepId,
        Guid UserId,
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        string Kind,
        string NameSnapshot,
        string Status,
        long ConcurrencyVersion
    );

    internal sealed record OperationReminderAuditProjection(
        Guid Id,
        Guid EntityId,
        string EntityKind,
        string Action,
        DateTimeOffset CreatedAt,
        System.Text.Json.JsonDocument? Details
    );

    internal sealed record ReminderSettingsSnapshot(
        bool RemindersEnabled,
        Guid? BoilStepId,
        Guid? MashInStepId,
        Guid? MashOutStepId,
        Guid? GravityCheckStepId
    );

    internal static IQueryable<BrewSessionRow> BuildTrackedSessionQueryable(
        IQueryable<BrewSessionRow> sessions,
        Guid ownerId,
        Guid brewSessionId
    ) => sessions.AsTracking().Where(s => s.UserId == ownerId && s.Id == brewSessionId);

    internal static IQueryable<ExistingReminderOperationProjection> BuildExistingOperationQueryable(
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        string idempotencyKey
    ) =>
        operations
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == idempotencyKey)
            .Select(op => new ExistingReminderOperationProjection(
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.TargetSessionId,
                op.CommittedAt
            ));

    internal static IQueryable<OwnedReminderStepProjection> BuildOwnedStepQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid sessionId,
        Guid stepId
    ) =>
        steps
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewSessionId == sessionId && s.Id == stepId)
            .Select(s => new OwnedReminderStepProjection(
                s.Id,
                s.UserId,
                s.BrewSessionId,
                s.BrewPlanId,
                s.PlanRevisionId,
                s.Kind,
                s.NameSnapshot,
                s.Status,
                s.ConcurrencyVersion
            ));

    internal static IQueryable<OperationReminderAuditProjection> BuildOperationAuditsQueryable(
        IQueryable<DomainAuditRow> audits,
        Guid ownerId,
        Guid operationId
    ) =>
        audits
            .AsNoTracking()
            .Where(a => a.UserId == ownerId && a.OperationId == operationId)
            .Select(a => new OperationReminderAuditProjection(
                a.Id,
                a.EntityId,
                a.EntityKind,
                a.Action,
                a.CreatedAt,
                a.Details
            ));
}
