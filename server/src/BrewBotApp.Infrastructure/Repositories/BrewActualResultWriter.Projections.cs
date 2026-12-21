using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewActualResultWriter
{
    internal sealed record SessionRootProjection(
        Guid Id,
        Guid UserId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        string Status,
        DateTimeOffset? ArchivedAt,
        long ConcurrencyVersion,
        Guid? CurrentCalculationId,
        Guid? BoilStepId
    );

    internal sealed record FrozenPlanChainProjection(
        Guid PlanId,
        Guid PlanUserId,
        long PlanConcurrencyVersion,
        Guid? FrozenRevisionId,
        Guid PlanRevisionId,
        Guid RevisionUserId,
        Guid RevisionPlanId,
        int RevisionNumber
    );

    internal sealed record BoilStepProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        string Kind,
        string Status,
        DateTimeOffset? ActualStartAt,
        DateTimeOffset? ActualEndAt,
        long ConcurrencyVersion
    );

    internal sealed record PreviousCalculationProjection(
        Guid Id,
        Guid UserId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        Guid? BrewSessionId,
        string Scope
    );

    internal sealed record PreviousCalculationMeasurementInputProjection(
        Guid Id,
        Guid UserId,
        Guid CalculationId,
        Guid BrewSessionId,
        string? Role,
        Guid MeasurementRevisionId,
        Guid? CorrectionId,
        Guid? MatchedRevisionId,
        Guid? MatchedCorrectionId
    );

    internal sealed record SelectionProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        string Role,
        Guid MeasurementId,
        long ConcurrencyVersion
    );

    internal sealed record MeasurementProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        string Kind,
        Guid? CurrentRevisionId,
        long ConcurrencyVersion
    );

    internal sealed record MeasurementRevisionProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid MeasurementId,
        int RevisionNumber,
        decimal RawValue,
        string RawUnit,
        string Method,
        string Stage,
        string FermentationContext,
        decimal? TemperatureC,
        decimal? InstrumentOffset,
        string? InstrumentOffsetUnit,
        decimal? CalibrationTemperatureC,
        decimal? WortCorrectionFactor,
        bool IsVoid
    );

    internal sealed record MeasurementCorrectionProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid MeasurementRevisionId,
        string FormulaKey,
        string FormulaVersion,
        string State,
        decimal? CorrectedValue,
        string? CorrectedUnit,
        Guid? OriginalExtractRevisionId,
        decimal? OriginalExtractBrix,
        string? UnavailableReason,
        DateTimeOffset CreatedAt
    );

    internal sealed record UsageProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId,
        Guid? CurrentRevisionId,
        long ConcurrencyVersion
    );

    internal sealed record UsageRevisionProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid UsageId,
        int RevisionNumber,
        Guid OperationId,
        bool IsVoid,
        string? IngredientKind,
        Guid? CanonicalAtUseId,
        string OriginalName,
        decimal Amount,
        string Unit,
        string? Form,
        decimal? AlphaAcidPercent,
        DateTimeOffset? OccurredAt
    );

    internal sealed record UsageEventProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid? UsageId,
        Guid OperationId,
        Guid? StepId
    );

    internal sealed record OwnedStepKeyProjection(
        Guid Id,
        Guid UserId,
        Guid BrewSessionId,
        Guid BrewPlanId,
        Guid PlanRevisionId
    );

    internal static IQueryable<SessionRootProjection> BuildSessionQueryable(
        IQueryable<BrewSessionRow> sessions,
        Guid ownerId,
        Guid sessionId
    ) =>
        sessions
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.Id == sessionId)
            .Select(s => new SessionRootProjection(
                s.Id,
                s.UserId,
                s.BrewPlanId,
                s.PlanRevisionId,
                s.Status,
                s.ArchivedAt,
                s.ConcurrencyVersion,
                s.CurrentCalculationId,
                s.BoilStepId
            ));

    internal static IQueryable<FrozenPlanChainProjection> BuildFrozenPlanChainQueryable(
        IQueryable<BrewPlanRow> plans,
        IQueryable<BrewPlanRevisionRow> revisions,
        Guid ownerId,
        Guid planId,
        Guid planRevisionId
    ) =>
        from p in plans.AsNoTracking()
        join r in revisions.AsNoTracking()
            on new { p.UserId, BrewPlanId = p.Id } equals new { r.UserId, r.BrewPlanId }
        where p.UserId == ownerId && p.Id == planId && r.Id == planRevisionId
        select new FrozenPlanChainProjection(
            p.Id,
            p.UserId,
            p.ConcurrencyVersion,
            p.FrozenRevisionId,
            r.Id,
            r.UserId,
            r.BrewPlanId,
            r.RevisionNumber
        );

    internal static IQueryable<BoilStepProjection> BuildBoilStepQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid sessionId,
        Guid boilStepId
    ) =>
        steps
            .AsNoTracking()
            .Where(st =>
                st.UserId == ownerId && st.BrewSessionId == sessionId && st.Id == boilStepId
            )
            .Select(st => new BoilStepProjection(
                st.Id,
                st.UserId,
                st.BrewSessionId,
                st.BrewPlanId,
                st.PlanRevisionId,
                st.Kind,
                st.Status,
                st.ActualStartAt,
                st.ActualEndAt,
                st.ConcurrencyVersion
            ));

    internal static IQueryable<PreviousCalculationProjection> BuildPreviousCalculationQueryable(
        IQueryable<BrewCalculationRow> calculations,
        Guid ownerId,
        Guid calculationId
    ) =>
        calculations
            .AsNoTracking()
            .Where(c => c.UserId == ownerId && c.Id == calculationId)
            .Select(c => new PreviousCalculationProjection(
                c.Id,
                c.UserId,
                c.BrewPlanId,
                c.PlanRevisionId,
                c.BrewSessionId,
                c.Scope
            ));

    internal static IQueryable<PreviousCalculationMeasurementInputProjection> BuildPreviousCalculationMeasurementInputsQueryable(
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
        select new PreviousCalculationMeasurementInputProjection(
            mi.Id,
            mi.UserId,
            mi.CalculationId,
            mi.BrewSessionId,
            mi.Role,
            mi.MeasurementRevisionId,
            mi.CorrectionId,
            r != null ? r.Id : null,
            c != null ? c.Id : null
        );

    internal static IQueryable<SelectionProjection> BuildSelectionsQueryable(
        IQueryable<BrewMeasurementSelectionRow> selections,
        Guid ownerId,
        Guid sessionId
    ) =>
        selections
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.BrewSessionId == sessionId)
            .Select(s => new SelectionProjection(
                s.Id,
                s.UserId,
                s.BrewSessionId,
                s.Role,
                s.MeasurementId,
                s.ConcurrencyVersion
            ));

    internal static IQueryable<MeasurementProjection> BuildMeasurementsBatchQueryable(
        IQueryable<BrewMeasurementRow> measurements,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> measurementIds
    ) =>
        measurements
            .AsNoTracking()
            .Where(m =>
                m.UserId == ownerId && m.BrewSessionId == sessionId && measurementIds.Contains(m.Id)
            )
            .Select(m => new MeasurementProjection(
                m.Id,
                m.UserId,
                m.BrewSessionId,
                m.Kind,
                m.CurrentRevisionId,
                m.ConcurrencyVersion
            ));

    internal static IQueryable<MeasurementRevisionProjection> BuildMeasurementRevisionsBatchQueryable(
        IQueryable<MeasurementRevisionRow> revisions,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> revisionIds
    ) =>
        revisions
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId && r.BrewSessionId == sessionId && revisionIds.Contains(r.Id)
            )
            .Select(r => new MeasurementRevisionProjection(
                r.Id,
                r.UserId,
                r.BrewSessionId,
                r.MeasurementId,
                r.RevisionNumber,
                r.RawValue,
                r.RawUnit,
                r.Method,
                r.Stage,
                r.FermentationContext,
                r.TemperatureC,
                r.InstrumentOffset,
                r.InstrumentOffsetUnit,
                r.CalibrationTemperatureC,
                r.WortCorrectionFactor,
                r.IsVoid
            ));

    internal static IQueryable<MeasurementCorrectionProjection> BuildMeasurementCorrectionsBatchQueryable(
        IQueryable<MeasurementCorrectionRow> corrections,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> revisionIds
    ) =>
        corrections
            .AsNoTracking()
            .Where(c =>
                c.UserId == ownerId
                && c.BrewSessionId == sessionId
                && revisionIds.Contains(c.MeasurementRevisionId)
            )
            .Select(c => new MeasurementCorrectionProjection(
                c.Id,
                c.UserId,
                c.BrewSessionId,
                c.MeasurementRevisionId,
                c.FormulaKey,
                c.FormulaVersion,
                c.State,
                c.CorrectedValue,
                c.CorrectedUnit,
                c.OriginalExtractRevisionId,
                c.OriginalExtractBrix,
                c.UnavailableReason,
                c.CreatedAt
            ));

    internal static IQueryable<UsageProjection> BuildUsagesQueryable(
        IQueryable<BrewIngredientUsageRow> usages,
        Guid ownerId,
        Guid sessionId
    ) =>
        usages
            .AsNoTracking()
            .Where(u => u.UserId == ownerId && u.BrewSessionId == sessionId)
            .Select(u => new UsageProjection(
                u.Id,
                u.UserId,
                u.BrewSessionId,
                u.BrewPlanId,
                u.PlanRevisionId,
                u.CurrentRevisionId,
                u.ConcurrencyVersion
            ));

    internal static IQueryable<UsageRevisionProjection> BuildUsageRevisionsBatchQueryable(
        IQueryable<BrewUsageRevisionRow> revisions,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> revisionIds
    ) =>
        revisions
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId && r.BrewSessionId == sessionId && revisionIds.Contains(r.Id)
            )
            .Select(r => new UsageRevisionProjection(
                r.Id,
                r.UserId,
                r.BrewSessionId,
                r.UsageId,
                r.RevisionNumber,
                r.OperationId,
                r.IsVoid,
                r.IngredientKind,
                r.CanonicalAtUseId,
                r.OriginalName,
                r.Amount,
                r.Unit,
                r.Form,
                r.AlphaAcidPercent,
                r.OccurredAt
            ));

    internal static IQueryable<UsageEventProjection> BuildUsageEventsBatchQueryable(
        IQueryable<BrewEventRow> events,
        IQueryable<BrewUsageRevisionRow> revisions,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> activeRevisionIds
    ) =>
        from e in events.AsNoTracking()
        join r in revisions.AsNoTracking()
            on new
            {
                e.UserId,
                e.BrewSessionId,
                e.UsageId,
                e.OperationId,
            } equals new
            {
                r.UserId,
                r.BrewSessionId,
                UsageId = (Guid?)r.UsageId,
                r.OperationId,
            }
        where
            e.UserId == ownerId
            && e.BrewSessionId == sessionId
            && e.UsageId.HasValue
            && r.UserId == ownerId
            && r.BrewSessionId == sessionId
            && activeRevisionIds.Contains(r.Id)
        select new UsageEventProjection(
            e.Id,
            e.UserId,
            e.BrewSessionId,
            e.UsageId,
            e.OperationId,
            e.StepId
        );

    internal static IQueryable<OwnedStepKeyProjection> BuildOwnedStepsBatchQueryable(
        IQueryable<BrewSessionStepRow> steps,
        Guid ownerId,
        Guid sessionId,
        IReadOnlyCollection<Guid> stepIds
    ) =>
        steps
            .AsNoTracking()
            .Where(st =>
                st.UserId == ownerId && st.BrewSessionId == sessionId && stepIds.Contains(st.Id)
            )
            .Select(st => new OwnedStepKeyProjection(
                st.Id,
                st.UserId,
                st.BrewSessionId,
                st.BrewPlanId,
                st.PlanRevisionId
            ));
}
