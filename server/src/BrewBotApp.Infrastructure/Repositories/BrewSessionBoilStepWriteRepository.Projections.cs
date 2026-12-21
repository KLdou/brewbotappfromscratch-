using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionBoilStepWriteRepository
{
    internal sealed record ExistingBoilStepOperationProjection(
        Guid Id,
        string Kind,
        string RequestHash,
        string Status,
        Guid? TargetSessionId,
        DateTimeOffset? CommittedAt
    );

    internal sealed record OwnedBoilStepProjection(
        Guid StepId,
        Guid UserId,
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        string Kind,
        string NameSnapshot,
        string Status,
        DateTimeOffset? ActualStartAt,
        DateTimeOffset? ActualEndAt,
        long ConcurrencyVersion
    );

    internal sealed record OwnedBoilConfirmationMessageProjection(
        string Role,
        string Kind,
        Guid? BrewSessionId
    );

    internal sealed record OperationBoilAuditRowProjection(
        Guid Id,
        Guid EntityId,
        string EntityKind,
        string Action,
        DateTimeOffset CreatedAt,
        System.Text.Json.JsonDocument? Details
    );

    internal sealed record OperationBoilConfirmationEvidenceProjection(
        string? ConfirmedPreviewHash,
        DateTimeOffset? ConfirmedAt,
        bool HasConfirmationSourceMessageId,
        bool HasEmptyConfirmationSourceMessageId,
        bool HasConfirmationCallbackDigest,
        bool HasValidConfirmationCallbackDigestLength
    );

    internal static IQueryable<ExistingBoilStepOperationProjection> BuildExistingOperationQueryable(
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        string idempotencyKey
    ) =>
        operations
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == idempotencyKey)
            .Select(op => new ExistingBoilStepOperationProjection(
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.TargetSessionId,
                op.CommittedAt
            ));

    internal static IQueryable<OwnedBoilStepProjection> BuildOwnedStepsBatchQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> stepIds
    ) =>
        steps
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId && s.BrewSessionId == sessionId && stepIds.Contains(s.Id)
            )
            .Select(s => new OwnedBoilStepProjection(
                s.Id,
                s.UserId,
                s.BrewSessionId,
                s.BrewPlanId,
                s.PlanRevisionId,
                s.Kind,
                s.NameSnapshot,
                s.Status,
                s.ActualStartAt,
                s.ActualEndAt,
                s.ConcurrencyVersion
            ));

    internal static IQueryable<OwnedBoilConfirmationMessageProjection> BuildOwnedConfirmationMessageQueryable(
        IQueryable<ConversationMessageRow> messages,
        Guid ownerId,
        Guid messageId
    ) =>
        messages
            .AsNoTracking()
            .Where(m => m.UserId == ownerId && m.Id == messageId)
            .Select(m => new OwnedBoilConfirmationMessageProjection(
                m.Role,
                m.Kind,
                m.BrewSessionId
            ));

    internal static IQueryable<OperationBoilAuditRowProjection> BuildOperationAuditsQueryable(
        IQueryable<DomainAuditRow> audits,
        Guid ownerId,
        Guid operationId
    ) =>
        audits
            .AsNoTracking()
            .Where(a => a.UserId == ownerId && a.OperationId == operationId)
            .Select(a => new OperationBoilAuditRowProjection(
                a.Id,
                a.EntityId,
                a.EntityKind,
                a.Action,
                a.CreatedAt,
                a.Details
            ));

    internal static IQueryable<OperationBoilConfirmationEvidenceProjection> BuildOperationConfirmationEvidenceQueryable(
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        Guid operationId
    ) =>
        operations
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.Id == operationId)
            .Select(op => new OperationBoilConfirmationEvidenceProjection(
                op.ConfirmedPreviewHash,
                op.ConfirmedAt,
                op.ConfirmationSourceMessageId != null,
                op.ConfirmationSourceMessageId == Guid.Empty,
                op.ConfirmationCallbackDigest != null,
                op.ConfirmationCallbackDigest != null && op.ConfirmationCallbackDigest.Length == 32
            ));
}
