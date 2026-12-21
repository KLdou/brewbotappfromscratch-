using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriteRepository
{
    internal sealed record ExistingRecalculateOperationProjection(
        Guid Id,
        string Kind,
        string RequestHash,
        string Status,
        Guid? TargetSessionId,
        DateTimeOffset? CommittedAt,
        bool HasConfirmedPreviewHash,
        bool HasConfirmedAt,
        bool HasConfirmationSourceMessageId,
        bool HasConfirmationCallbackDigest
    );

    internal sealed record OperationActualResultAuditRowProjection(
        Guid Id,
        Guid EntityId,
        string EntityKind,
        string Action,
        DateTimeOffset CreatedAt,
        JsonDocument? Details
    );

    internal sealed record ReplayCalculationProjection(
        Guid Id,
        Guid UserId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        Guid? BrewSessionId,
        string Scope,
        long PlanVersion,
        long? SessionVersion,
        string EngineVersion,
        string? IbuMethod,
        string? IbuFormulaVersion,
        string? AbvMethod,
        string? AbvFormulaVersion,
        decimal? EffectiveEfficiencyPercent,
        string? EffectiveEfficiencyBasis,
        string EfficiencySource,
        decimal? PreBoilMl,
        decimal? PostBoilMl,
        decimal? IntoFermenterMl,
        decimal? PackagedMl,
        decimal? PredictedIntoFermenterMl,
        decimal? Ibu,
        decimal? ColorEbc,
        decimal? OgBrix,
        decimal? FgBrix,
        decimal? AbvPercent,
        string[] MissingInputCodes,
        DateTimeOffset CreatedAt,
        Guid? BoilStepId,
        long? BoilStepVersion,
        string? BoilStepStatus,
        DateTimeOffset? BoilStartedAt,
        DateTimeOffset? BoilEndedAt
    );

    internal sealed record ReplayMeasurementInputProjection(
        Guid Id,
        Guid UserId,
        Guid CalculationId,
        Guid BrewSessionId,
        string? Role,
        Guid MeasurementRevisionId,
        Guid? CorrectionId,
        Guid? MatchedRevisionId,
        Guid? RevisionMeasurementId,
        int? RevisionNumber,
        bool? RevisionIsVoid,
        Guid? MatchedCorrectionId,
        string? CorrectionFormulaKey,
        string? CorrectionFormulaVersion,
        string? CorrectionState,
        decimal? CorrectionCorrectedValue,
        string? CorrectionCorrectedUnit,
        Guid? CorrectionOriginalExtractRevisionId,
        decimal? CorrectionOriginalExtractBrix,
        string? CorrectionUnavailableReason,
        DateTimeOffset? CorrectionCreatedAt
    );

    internal sealed record ReplayUsageInputProjection(
        Guid Id,
        Guid UserId,
        Guid CalculationId,
        Guid BrewSessionId,
        Guid UsageRevisionId,
        Guid? CanonicalAtCalculationId,
        Guid? IngredientReferenceId,
        decimal? EffectiveExtractAsIsPercent,
        string EffectiveExtractAsIsPercentSource,
        decimal? EffectiveAlphaAcidPercent,
        string EffectiveAlphaAcidPercentSource,
        decimal? EffectiveColorEbc,
        string EffectiveColorEbcSource,
        Guid? MatchedRevisionId,
        Guid? UsageId,
        int? RevisionNumber,
        bool? RevisionIsVoid
    );

    internal sealed record CreatedCorrectionExistenceProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid MeasurementRevisionId,
        DateTimeOffset CreatedAt
    );

    internal static IQueryable<ExistingRecalculateOperationProjection> BuildExistingOperationQueryable(
        IQueryable<DomainOperationRow> operations,
        Guid ownerId,
        string idempotencyKey
    ) =>
        operations
            .AsNoTracking()
            .Where(op => op.UserId == ownerId && op.IdempotencyKey == idempotencyKey)
            .Select(op => new ExistingRecalculateOperationProjection(
                op.Id,
                op.Kind,
                op.RequestHash,
                op.Status,
                op.TargetSessionId,
                op.CommittedAt,
                op.ConfirmedPreviewHash != null,
                op.ConfirmedAt != null,
                op.ConfirmationSourceMessageId != null,
                op.ConfirmationCallbackDigest != null
            ));

    internal static IQueryable<OperationActualResultAuditRowProjection> BuildOperationAuditsQueryable(
        IQueryable<DomainAuditRow> audits,
        Guid ownerId,
        Guid operationId
    ) =>
        audits
            .AsNoTracking()
            .Where(a => a.UserId == ownerId && a.OperationId == operationId)
            .Select(a => new OperationActualResultAuditRowProjection(
                a.Id,
                a.EntityId,
                a.EntityKind,
                a.Action,
                a.CreatedAt,
                a.Details
            ));

    internal static IQueryable<ReplayCalculationProjection> BuildReplayCalculationQueryable(
        IQueryable<BrewCalculationRow> calculations,
        Guid ownerId,
        Guid calculationId
    ) =>
        calculations
            .AsNoTracking()
            .Where(c => c.UserId == ownerId && c.Id == calculationId)
            .Select(c => new ReplayCalculationProjection(
                c.Id,
                c.UserId,
                c.BrewPlanId,
                c.PlanRevisionId,
                c.BrewSessionId,
                c.Scope,
                c.PlanVersion,
                c.SessionVersion,
                c.EngineVersion,
                c.IbuMethod,
                c.IbuFormulaVersion,
                c.AbvMethod,
                c.AbvFormulaVersion,
                c.EffectiveEfficiencyPercent,
                c.EffectiveEfficiencyBasis,
                c.EfficiencySource,
                c.PreBoilMl,
                c.PostBoilMl,
                c.IntoFermenterMl,
                c.PackagedMl,
                c.PredictedIntoFermenterMl,
                c.Ibu,
                c.ColorEbc,
                c.OgBrix,
                c.FgBrix,
                c.AbvPercent,
                c.MissingInputCodes,
                c.CreatedAt,
                c.BoilStepId,
                c.BoilStepVersion,
                c.BoilStepStatus,
                c.BoilStartedAt,
                c.BoilEndedAt
            ));

    internal static IQueryable<ReplayMeasurementInputProjection> BuildReplayMeasurementInputsBatchQueryable(
        IQueryable<CalculationMeasurementInputRow> inputs,
        IQueryable<MeasurementRevisionRow> revisions,
        IQueryable<MeasurementCorrectionRow> corrections,
        Guid ownerId,
        Guid calculationId
    ) =>
        from mi in inputs.AsNoTracking()
        where mi.UserId == ownerId && mi.CalculationId == calculationId
        join r in revisions.AsNoTracking()
            on new
            {
                mi.UserId,
                mi.BrewSessionId,
                Id = mi.MeasurementRevisionId,
            } equals new
            {
                r.UserId,
                r.BrewSessionId,
                r.Id,
            }
            into revJoin
        from r in revJoin.DefaultIfEmpty()
        join c in corrections.AsNoTracking()
            on new
            {
                mi.UserId,
                mi.BrewSessionId,
                mi.MeasurementRevisionId,
                Id = mi.CorrectionId,
            } equals new
            {
                c.UserId,
                c.BrewSessionId,
                c.MeasurementRevisionId,
                Id = (Guid?)c.Id,
            }
            into corrJoin
        from c in corrJoin.DefaultIfEmpty()
        select new ReplayMeasurementInputProjection(
            mi.Id,
            mi.UserId,
            mi.CalculationId,
            mi.BrewSessionId,
            mi.Role,
            mi.MeasurementRevisionId,
            mi.CorrectionId,
            r != null ? r.Id : null,
            r != null ? r.MeasurementId : null,
            r != null ? r.RevisionNumber : null,
            r != null ? r.IsVoid : null,
            c != null ? c.Id : null,
            c != null ? c.FormulaKey : null,
            c != null ? c.FormulaVersion : null,
            c != null ? c.State : null,
            c != null ? c.CorrectedValue : null,
            c != null ? c.CorrectedUnit : null,
            c != null ? c.OriginalExtractRevisionId : null,
            c != null ? c.OriginalExtractBrix : null,
            c != null ? c.UnavailableReason : null,
            c != null ? c.CreatedAt : null
        );

    internal static IQueryable<ReplayUsageInputProjection> BuildReplayUsageInputsBatchQueryable(
        IQueryable<CalculationUsageInputRow> inputs,
        IQueryable<BrewUsageRevisionRow> revisions,
        Guid ownerId,
        Guid calculationId
    ) =>
        from ui in inputs.AsNoTracking()
        where ui.UserId == ownerId && ui.CalculationId == calculationId
        join r in revisions.AsNoTracking()
            on new
            {
                ui.UserId,
                ui.BrewSessionId,
                Id = ui.UsageRevisionId,
            } equals new
            {
                r.UserId,
                r.BrewSessionId,
                r.Id,
            }
            into revJoin
        from r in revJoin.DefaultIfEmpty()
        select new ReplayUsageInputProjection(
            ui.Id,
            ui.UserId,
            ui.CalculationId,
            ui.BrewSessionId,
            ui.UsageRevisionId,
            ui.CanonicalAtCalculationId,
            ui.IngredientReferenceId,
            ui.EffectiveExtractAsIsPercent,
            ui.EffectiveExtractAsIsPercentSource,
            ui.EffectiveAlphaAcidPercent,
            ui.EffectiveAlphaAcidPercentSource,
            ui.EffectiveColorEbc,
            ui.EffectiveColorEbcSource,
            r != null ? r.Id : null,
            r != null ? r.UsageId : null,
            r != null ? r.RevisionNumber : null,
            r != null ? r.IsVoid : null
        );

    internal static IQueryable<CreatedCorrectionExistenceProjection> BuildCreatedCorrectionsBatchQueryable(
        IQueryable<MeasurementCorrectionRow> corrections,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> correctionIds
    ) =>
        corrections
            .AsNoTracking()
            .Where(c =>
                c.UserId == ownerId && c.BrewSessionId == sessionId && correctionIds.Contains(c.Id)
            )
            .Select(c => new CreatedCorrectionExistenceProjection(
                c.Id,
                c.UserId,
                c.BrewSessionId,
                c.MeasurementRevisionId,
                c.CreatedAt
            ));
}
